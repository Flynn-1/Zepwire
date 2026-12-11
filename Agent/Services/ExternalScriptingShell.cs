using Microsoft.Extensions.Logging;
using Zepwire.Agent.Interfaces;
using Zepwire.Shared.Dtos;
using Zepwire.Shared.Enums;
using System;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;
using System.Threading;
using System.Timers;
using System.Security.Principal;
using Zepwire.Desktop.Native.Windows;
using Zepwire.Shared.Utilities;
using System.Threading.Tasks;

namespace Zepwire.Agent.Services;

public interface IExternalScriptingShell : IDisposable, IScriptingShell
{
    Process? ShellProcess { get; }
    Task Init(ScriptingShell shell, string shellProcessName, string lineEnding, string connectionId, bool runAsSystem);
    Task<ScriptResultDto> WriteInput(string input, TimeSpan timeout);
}

public class ExternalScriptingShell : IExternalScriptingShell
{
    private static readonly Regex SafeUnixUsernameRegex = new("^[a-zA-Z0-9._-]+$", RegexOptions.Compiled | RegexOptions.CultureInvariant, TimeSpan.FromSeconds(1));

    private readonly IConfigService _configService;
    private readonly ILogger<ExternalScriptingShell> _logger;
    private readonly ManualResetEvent _outputDone = new(false);
    private readonly SemaphoreSlim _writeLock = new(1, 1);
    private bool _disposedValue;
    private string _errorOut = string.Empty;
    private string _lastInputID = string.Empty;
    private string _lineEnding = Environment.NewLine;
    private System.Timers.Timer _processIdleTimeout = new(TimeSpan.FromMinutes(10))
    {
        AutoReset = false
    };

    private string? _senderConnectionId;
    private ScriptingShell _shell;
    private string _standardOut = string.Empty;
    public ExternalScriptingShell(
        IConfigService configService,
        ILogger<ExternalScriptingShell> logger)
    {
        _configService = configService;
        _logger = logger;
    }

    public bool IsDisposed => _disposedValue;

    public Process? ShellProcess { get; private set; }

    public void Dispose()
    {
        Dispose(disposing: true);
        GC.SuppressFinalize(this);
    }

    public async Task Init(ScriptingShell shell, string shellProcessName, string lineEnding, string connectionId, bool runAsSystem)
    {
        _shell = shell;
        _lineEnding = lineEnding;
        _senderConnectionId = connectionId;

        var psi = new ProcessStartInfo(shellProcessName)
        {
            WindowStyle = ProcessWindowStyle.Hidden,
            CreateNoWindow = true,
            UseShellExecute = false,
            RedirectStandardError = true,
            RedirectStandardInput = true,
            RedirectStandardOutput = true
        };

        var configInfo = _configService.GetConnectionInfo();
        psi.Environment["DeviceId"] = configInfo.DeviceID ?? string.Empty;
        psi.Environment["ServerUrl"] = configInfo.Host ?? string.Empty;

        if (!runAsSystem && (OperatingSystem.IsLinux() || OperatingSystem.IsMacOS()))
        {
            if (string.Equals(Environment.UserName, "root", StringComparison.OrdinalIgnoreCase))
            {
                psi = BuildPrivilegeDroppedUnixStartInfo(shellProcessName, configInfo.DeviceID, configInfo.Host);
            }
        }

        ShellProcess = new Process
        {
            StartInfo = psi
        };
        ShellProcess.ErrorDataReceived += ShellProcess_ErrorDataReceived;
        ShellProcess.OutputDataReceived += ShellProcess_OutputDataReceived;

        if (OperatingSystem.IsWindows() && !runAsSystem)
        {
            using var currentIdentity = WindowsIdentity.GetCurrent();
            if (currentIdentity.IsSystem)
            {
                var token = Win32Interop.GetInteractiveUserToken();
                if (token == nint.Zero)
                {
                    Dispose();
                    throw new InvalidOperationException("Cannot start external user shell: no interactive logged-in user session found, and fallback to SYSTEM is prohibited.");
                }

                try
                {
                    using var identity = new WindowsIdentity(token);
                    Kernel32.CloseHandle(token);
                    WindowsIdentity.RunImpersonated(identity.AccessToken, () =>
                    {
                        if (!ShellProcess.Start())
                        {
                            throw new InvalidOperationException("ShellProcess.Start() returned false under user impersonation.");
                        }
                    });
                }
                catch (Exception ex)
                {
                    _logger.LogError(ex, "Failed to start external shell in interactive user context; refusing SYSTEM fallback.");
                    Dispose();
                    throw new InvalidOperationException("Failed to start external shell as interactive user; refusing to fall back to SYSTEM.", ex);
                }
            }
            else
            {
                ShellProcess.Start();
            }
        }
        else
        {
            ShellProcess.Start();
        }

        if (ShellProcess != null)
        {
            try
            {
                ShellProcess.StandardInput.AutoFlush = true;
            }
            catch { }
            ShellProcess.BeginErrorReadLine();
            ShellProcess.BeginOutputReadLine();
        }

        _processIdleTimeout = new System.Timers.Timer(TimeSpan.FromMinutes(10))
        {
            AutoReset = false
        };
        _processIdleTimeout.Elapsed += ProcessIdleTimeout_Elapsed;
        _processIdleTimeout.Start();

        if (shell == ScriptingShell.WinPS)
        {
            await WriteInput("$VerbosePreference = \"Continue\";", TimeSpan.FromSeconds(5));
            await WriteInput("$DebugPreference = \"Continue\";", TimeSpan.FromSeconds(5));
            await WriteInput("$InformationPreference = \"Continue\";", TimeSpan.FromSeconds(5));
            await WriteInput("$WarningPreference = \"Continue\";", TimeSpan.FromSeconds(5));
        }
    }

    private ProcessStartInfo BuildPrivilegeDroppedUnixStartInfo(string shellProcessName, string? deviceId, string? host)
    {
        var targetUser = ResolveNonRootUnixUser();
        _logger.LogInformation("Dropping root privileges to '{User}' for non-system shell execution ({Shell}).", targetUser, shellProcessName);

        ProcessStartInfo psi;
        if (OperatingSystem.IsLinux() && (File.Exists("/usr/sbin/runuser") || File.Exists("/sbin/runuser")))
        {
            var runuserBin = File.Exists("/usr/sbin/runuser") ? "/usr/sbin/runuser" : "/sbin/runuser";
            psi = new ProcessStartInfo(runuserBin)
            {
                UseShellExecute = false,
                CreateNoWindow = true,
                RedirectStandardError = true,
                RedirectStandardInput = true,
                RedirectStandardOutput = true
            };
            psi.ArgumentList.Add("-u");
            psi.ArgumentList.Add(targetUser);
            psi.ArgumentList.Add("--");
            psi.ArgumentList.Add(shellProcessName);
        }
        else if (File.Exists("/usr/bin/sudo"))
        {
            psi = new ProcessStartInfo("/usr/bin/sudo")
            {
                UseShellExecute = false,
                CreateNoWindow = true,
                RedirectStandardError = true,
                RedirectStandardInput = true,
                RedirectStandardOutput = true
            };
            psi.ArgumentList.Add("-n");
            psi.ArgumentList.Add("-u");
            psi.ArgumentList.Add(targetUser);
            psi.ArgumentList.Add("--");
            psi.ArgumentList.Add(shellProcessName);
        }
        else if (File.Exists("/usr/bin/su") || File.Exists("/bin/su"))
        {
            var suBin = File.Exists("/usr/bin/su") ? "/usr/bin/su" : "/bin/su";
            psi = new ProcessStartInfo(suBin)
            {
                UseShellExecute = false,
                CreateNoWindow = true,
                RedirectStandardError = true,
                RedirectStandardInput = true,
                RedirectStandardOutput = true
            };
            psi.ArgumentList.Add("-");
            psi.ArgumentList.Add(targetUser);
            psi.ArgumentList.Add("-c");
            psi.ArgumentList.Add(shellProcessName);
        }
        else
        {
            throw new InvalidOperationException("Cannot drop privileges for non-root shell execution: neither runuser, sudo, nor su is available.");
        }

        psi.Environment["DeviceId"] = deviceId ?? string.Empty;
        psi.Environment["ServerUrl"] = host ?? string.Empty;
        return psi;
    }

    private string ResolveNonRootUnixUser()
    {
        try
        {
            if (OperatingSystem.IsMacOS() && File.Exists("/usr/bin/stat"))
            {
                using var proc = Process.Start(new ProcessStartInfo("/usr/bin/stat")
                {
                    ArgumentList = { "-f", "%Su", "/dev/console" },
                    RedirectStandardOutput = true,
                    UseShellExecute = false,
                    CreateNoWindow = true
                });
                var consoleUser = proc?.StandardOutput.ReadToEnd().Trim();
                proc?.WaitForExit(2000);
                if (!string.IsNullOrWhiteSpace(consoleUser) &&
                    consoleUser != "root" &&
                    consoleUser != "loginwindow" &&
                    consoleUser != "_securityagent" &&
                    consoleUser != "_mbsetupuser" &&
                    SafeUnixUsernameRegex.IsMatch(consoleUser))
                {
                    return consoleUser;
                }
            }
            else if (OperatingSystem.IsLinux() && File.Exists("/usr/bin/who"))
            {
                using var proc = Process.Start(new ProcessStartInfo("/usr/bin/who")
                {
                    RedirectStandardOutput = true,
                    UseShellExecute = false,
                    CreateNoWindow = true
                });
                var whoOut = proc?.StandardOutput.ReadToEnd();
                proc?.WaitForExit(2000);
                if (!string.IsNullOrWhiteSpace(whoOut))
                {
                    foreach (var line in whoOut.Split('\n', StringSplitOptions.RemoveEmptyEntries))
                    {
                        var candidate = line.Split(' ', StringSplitOptions.RemoveEmptyEntries).FirstOrDefault();
                        if (!string.IsNullOrWhiteSpace(candidate) &&
                            candidate != "root" &&
                            SafeUnixUsernameRegex.IsMatch(candidate))
                        {
                            return candidate;
                        }
                    }
                }
            }
        }
        catch (Exception ex)
        {
            _logger.LogDebug(ex, "Could not detect active console user; falling back to 'nobody'.");
        }

        return "nobody";
    }

    public async Task<ScriptResultDto> WriteInput(string input, TimeSpan timeout)
    {
        if (_disposedValue)
        {
            throw new ObjectDisposedException(nameof(ExternalScriptingShell));
        }

        await _writeLock.WaitAsync();
        var sw = Stopwatch.StartNew();

        try
        {
            if (ShellProcess?.HasExited != false)
            {
                throw new InvalidOperationException("Shell process is not running.");
            }

            _processIdleTimeout.Stop();
            _processIdleTimeout.Start();
            _outputDone.Reset();

            _standardOut = "";
            _errorOut = "";
            _lastInputID = Guid.NewGuid().ToString();
            
            ShellProcess.StandardInput.Write(input + _lineEnding);
            ShellProcess.StandardInput.Write("echo " + _lastInputID + _lineEnding);
            try
            {
                ShellProcess.StandardInput.Flush();
            }
            catch { }

            var waitTimeoutMs = (int)timeout.TotalMilliseconds;
            var tExit = Task.Run(() => ShellProcess.WaitForExit(waitTimeoutMs));
            var tDone = Task.Run(() => _outputDone.WaitOne(waitTimeoutMs));

            var completedTask = await Task.WhenAny(tExit, tDone).ConfigureAwait(false);
            var result = await completedTask.ConfigureAwait(false);

            if (!result)
            {
                return GeneratePartialResult(input, sw.Elapsed);
            }

            return GenerateCompletedResult(input, sw.Elapsed);
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Error while writing input to scripting shell.");
            _errorOut += Environment.NewLine + ex.Message;

            // Something's wrong.  Let the next command start a new session.
            Dispose();
        }
        finally
        {
            _writeLock.Release();
        }

        return GeneratePartialResult(input, sw.Elapsed);
    }

    protected virtual void Dispose(bool disposing)
    {
        if (!_disposedValue)
        {
            if (disposing)
            {
                try
                {
                    _processIdleTimeout?.Stop();
                    _processIdleTimeout?.Dispose();
                }
                catch { }

                try
                {
                    if (ShellProcess != null)
                    {
                        if (!ShellProcess.HasExited)
                        {
                            ShellProcess.Kill(entireProcessTree: true);
                        }
                        ShellProcess.Dispose();
                        ShellProcess = null;
                    }
                }
                catch (Exception ex)
                {
                    _logger.LogError(ex, "Error while disposing scripting shell process.");
                }

                try
                {
                    _outputDone.Dispose();
                }
                catch { }

                try
                {
                    _writeLock.Dispose();
                }
                catch { }
            }

            _disposedValue = true;
        }
    }

    private ScriptResultDto GenerateCompletedResult(string input, TimeSpan runtime)
    {
        return new ScriptResultDto()
        {
            Shell = _shell,
            RunTime = runtime,
            ScriptInput = input,
            SenderConnectionID = _senderConnectionId,
            DeviceID = _configService.GetConnectionInfo().DeviceID,
            StandardOutput = _standardOut.Split(Environment.NewLine),
            ErrorOutput = _errorOut.Split(Environment.NewLine),
            HadErrors = !string.IsNullOrWhiteSpace(_errorOut) ||
                (ShellProcess?.HasExited == true && ShellProcess.ExitCode != 0)
        };
    }

    private ScriptResultDto GeneratePartialResult(string input, TimeSpan runtime)
    {
        var partialResult = new ScriptResultDto()
        {
            Shell = _shell,
            RunTime = runtime,
            ScriptInput = input,
            SenderConnectionID = _senderConnectionId,
            DeviceID = _configService.GetConnectionInfo().DeviceID,
            StandardOutput = _standardOut.Split(Environment.NewLine),
            ErrorOutput = (new[] { "WARNING: The command execution timed out and was forced to return before finishing.  " +
                "The results may be partial, and the terminal process has been reset.  " +
                "Please note that interactive commands aren't supported."})
                .Concat(_errorOut.Split(Environment.NewLine))
                .ToArray(),
            HadErrors = !string.IsNullOrWhiteSpace(_errorOut) ||
                (ShellProcess?.HasExited == true && ShellProcess.ExitCode != 0)
        };
        Dispose();
        return partialResult;
    }
    private void ProcessIdleTimeout_Elapsed(object? sender, ElapsedEventArgs e)
    {
        Dispose();
    }

    private void ShellProcess_ErrorDataReceived(object sender, DataReceivedEventArgs e)
    {
        if (e?.Data != null)
        {
            _errorOut += e.Data + Environment.NewLine;
        }
    }

    private void ShellProcess_OutputDataReceived(object sender, DataReceivedEventArgs e)
    {
        if (e.Data?.Contains(_lastInputID) == true)
        {
            _outputDone.Set();
        }
        else
        {
            _standardOut += e.Data + Environment.NewLine;
        }

    }
}
