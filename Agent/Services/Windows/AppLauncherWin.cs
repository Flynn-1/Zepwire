using Microsoft.AspNetCore.SignalR.Client;
using Microsoft.Extensions.Logging;
using Zepwire.Agent.Interfaces;
using Zepwire.Shared.Models;
using Zepwire.Shared.Utilities;
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Runtime.Versioning;
using System.Security.Principal;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using System.Linq;
using Zepwire.Desktop.Native.Windows;

namespace Zepwire.Agent.Services.Windows;

[SupportedOSPlatform("windows")]
public class AppLauncherWin : IAppLauncher
{
    private readonly IConfigService _configService;
    private readonly ILogger<AppLauncherWin> _logger;
    private readonly string _rcBinaryPath = Environment.ProcessPath ?? Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "Zepwire_Agent.exe");

    private ConnectionInfo _connectionInfo => _configService.GetConnectionInfo();

    public AppLauncherWin(IConfigService configService, ILogger<AppLauncherWin> logger)
    {
        _configService = configService;
        _logger = logger;
    }

    public async Task<int> LaunchChatService(string pipeName, string userConnectionId, string requesterName, string orgName, string orgId, HubConnection hubConnection)
    {
        try
        {
            if (!File.Exists(_rcBinaryPath))
            {
                await hubConnection.SendAsync("DisplayMessage", "Chat executable not found on target device.", "Executable not found on device.", "bg-danger", userConnectionId);
            }


            // Start Desktop app.
            await hubConnection.SendAsync("DisplayMessage", $"Starting chat service.", "Starting chat service.", "bg-success", userConnectionId);
            var safeHost = ValidateArg(_connectionInfo.Host, nameof(_connectionInfo.Host));
            var safePipeName = ValidateArg(pipeName, nameof(pipeName));
            var safeRequesterName = ValidateArg(requesterName, nameof(requesterName));
            var safeUserConnectionId = ValidateArg(userConnectionId, nameof(userConnectionId));
            var safeOrgName = ValidateArg(orgName, nameof(orgName));
            var safeOrgId = ValidateArg(orgId, nameof(orgId));

            if (WindowsIdentity.GetCurrent().IsSystem)
            {
                var args = new[]
                {
                    "--mode", "Chat",
                    "--host", safeHost,
                    "--pipe-name", safePipeName,
                    "--requester-name", safeRequesterName,
                    "--org-name", safeOrgName,
                    "--org-id", safeOrgId
                };
                var result = Win32Interop.CreateInteractiveUserProcess(
                    BuildWindowsCommandLine(_rcBinaryPath, args),
                    targetSessionId: -1,
                    hiddenWindow: false,
                    out var procInfo);
                if (!result)
                {
                    await hubConnection.SendAsync("DisplayMessage",
                        "Chat service failed to start on target device.",
                        "Failed to start chat service.",
                        "bg-danger",
                        userConnectionId);
                }
                else
                {
                    return procInfo.dwProcessId;
                }
            }
            else
            {
                var psi = BuildProcessStartInfo(_rcBinaryPath, new[]
                {
                    "--mode", "Chat",
                    "--host", safeHost,
                    "--requester-name", safeUserConnectionId,
                    "--org-name", safeOrgName,
                    "--org-id", safeOrgId,
                    "--pipe-name", safePipeName
                });
                return Process.Start(psi)?.Id ?? -1;
            }
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Error while launching chat.");
            await hubConnection.SendAsync("DisplayMessage",
                "Chat service failed to start on target device.",
                "Failed to start chat service.",
                "bg-danger",
                userConnectionId);
        }
        return -1;
    }

    public async Task LaunchRemoteControl(int targetSessionId, string sessionId, string accessKey, string userConnectionId, string requesterName, string orgName, string orgId, HubConnection hubConnection)
    {
        try
        {
            if (!File.Exists(_rcBinaryPath))
            {
                await hubConnection.SendAsync("DisplayMessage",
                    "Remote control executable not found on target device.",
                    "Executable not found on device.",
                    "bg-danger",
                    userConnectionId);
                return;
            }


            // Start Desktop app.
            await hubConnection.SendAsync("DisplayMessage",
                "Starting remote control",
                "Starting remote control",
                "bg-success",
                userConnectionId);

            var remoteArgs = new[]
            {
                "--mode", "Unattended",
                "--host", ValidateArg(_connectionInfo.Host, nameof(_connectionInfo.Host)),
                "--requester-name", ValidateArg(requesterName, nameof(requesterName)),
                "--org-name", ValidateArg(orgName, nameof(orgName)),
                "--org-id", ValidateArg(orgId, nameof(orgId)),
                "--session-id", ValidateArg(sessionId, nameof(sessionId)),
                "--access-key", ValidateArg(accessKey, nameof(accessKey)),
                // F-08: the desktop component authenticates to DesktopHub with the device token.
                "--device-token", ValidateArg(_connectionInfo.ServerVerificationToken, nameof(_connectionInfo.ServerVerificationToken))
            };

            if (WindowsIdentity.GetCurrent().IsSystem)
            {
                var result = Win32Interop.CreateInteractiveSystemProcess(
                    BuildWindowsCommandLine(_rcBinaryPath, remoteArgs),
                    targetSessionId: targetSessionId,
                    hiddenWindow: true,
                    out _);
                if (!result)
                {
                    await hubConnection.SendAsync("DisplayMessage",
                        "Remote control failed to start on target device.",
                        "Failed to start remote control.",
                        "bg-danger",
                        userConnectionId);
                }
            }
            else
            {
                var psi = BuildProcessStartInfo(
                    _rcBinaryPath,
                    remoteArgs,
                    createNoWindow: true,
                    windowStyle: ProcessWindowStyle.Hidden);
                Process.Start(psi);
            }
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Error while launching remote control.");
            await hubConnection.SendAsync("DisplayMessage",
                "Remote control failed to start on target device.",
                "Failed to start remote control.",
                "bg-danger",
                userConnectionId);
        }
    }
    public async Task RestartScreenCaster(string[] viewerIds, string sessionId, string accessKey, string userConnectionId, string requesterName, string orgName, string orgId, HubConnection hubConnection, int targetSessionID = -1)
    {
        try
        {
            // Start Desktop app.                 
            _logger.LogInformation("Restarting screen caster.");
            var safeViewers = string.Join(",", viewerIds.Select(v => ValidateArg(v, nameof(viewerIds))));
            var relaunchArgs = new[]
            {
                "--mode", "Unattended",
                "--relaunch", "true",
                "--host", ValidateArg(_connectionInfo.Host, nameof(_connectionInfo.Host)),
                "--requester-name", ValidateArg(requesterName, nameof(requesterName)),
                "--org-name", ValidateArg(orgName, nameof(orgName)),
                "--org-id", ValidateArg(orgId, nameof(orgId)),
                "--session-id", ValidateArg(sessionId, nameof(sessionId)),
                "--access-key", ValidateArg(accessKey, nameof(accessKey)),
                "--device-token", ValidateArg(_connectionInfo.ServerVerificationToken, nameof(_connectionInfo.ServerVerificationToken)),
                "--viewers", safeViewers
            };

            if (WindowsIdentity.GetCurrent().IsSystem)
            {
                // Give a little time for session changing, etc.
                await Task.Delay(1000);

                var result = Win32Interop.CreateInteractiveSystemProcess(
                    BuildWindowsCommandLine(_rcBinaryPath, relaunchArgs),
                    targetSessionId: targetSessionID,
                    hiddenWindow: true,
                    out _);

                if (!result)
                {
                    _logger.LogWarning("Failed to relaunch screen caster.");
                    await hubConnection.SendAsync("SendConnectionFailedToViewers", viewerIds);
                    await hubConnection.SendAsync("DisplayMessage",
                        "Remote control failed to start on target device.",
                        "Failed to start remote control.",
                        "bg-danger",
                        userConnectionId);
                }
            }
            else
            {
                var psi = BuildProcessStartInfo(
                    _rcBinaryPath,
                    relaunchArgs,
                    createNoWindow: true,
                    windowStyle: ProcessWindowStyle.Hidden);
                Process.Start(psi);
            }
        }
        catch (Exception ex)
        {
            await hubConnection.SendAsync("SendConnectionFailedToViewers", viewerIds);
            _logger.LogError(ex, "Error while restarting screen caster.");
            throw;
        }
    }

    public void LaunchTray()
    {
        try
        {
            var freshInfo = _configService.GetConnectionInfo();
            if (string.IsNullOrWhiteSpace(freshInfo.Host))
            {
                _logger.LogWarning("Connection host is not configured yet. Skipping tray launch.");
                return;
            }

            if (IsTrayRunning())
            {
                _logger.LogInformation("Tray icon process is already running in active session. Skipping launch.");
                return;
            }

            if (!File.Exists(_rcBinaryPath))
            {
                _logger.LogWarning("Agent binary not found at {RcBinaryPath}. Tray will not be launched.", _rcBinaryPath);
                return;
            }

            var trayArgs = new[]
            {
                "--mode", "Tray",
                "--host", ValidateArg(freshInfo.Host, nameof(freshInfo.Host)),
                "--org-id", ValidateArg(freshInfo.OrganizationID, nameof(freshInfo.OrganizationID))
            };

            if (WindowsIdentity.GetCurrent().IsSystem)
            {
                // Check if explorer is running in the active session. If not, do not start yet.
                var activeSessionId = Win32Interop.ResolveWindowsSession(-1);
                var explorerRunning = System.Linq.Enumerable.Any(Process.GetProcessesByName("explorer"), p => (uint)p.SessionId == activeSessionId);
                if (!explorerRunning)
                {
                    _logger.LogInformation("No active explorer process in session {SessionId}. Skipping tray launch.", activeSessionId);
                    return;
                }

                var result = Win32Interop.CreateInteractiveUserProcess(
                    BuildWindowsCommandLine(_rcBinaryPath, trayArgs),
                    targetSessionId: -1,
                    hiddenWindow: false,
                    out _);
                if (!result)
                {
                    _logger.LogWarning("Failed to start Agent Tray via CreateInteractiveUserProcess.");
                }
                else
                {
                    _logger.LogInformation("Successfully launched Agent Tray in session {SessionId}.", activeSessionId);
                }
            }
            else
            {
                Process.Start(BuildProcessStartInfo(_rcBinaryPath, trayArgs));
            }
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Error while launching tray icon.");
        }
    }

    public bool IsTrayRunning()
    {
        try
        {
            var activeSessionId = Win32Interop.ResolveWindowsSession(-1);
            if (activeSessionId == 0) return false;

            var currentProcId = Environment.ProcessId;
            var candidates = Process.GetProcessesByName("Zepwire_Agent")
                .Concat(Process.GetProcessesByName("Zepwire_Desktop"));

            foreach (var p in candidates)
            {
                if (p.Id == currentProcId) continue;
                if ((uint)p.SessionId == activeSessionId && p.SessionId != 0)
                {
                    return true;
                }
            }
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Error checking if Agent Tray process is running.");
        }
        return false;
    }

    private static string ValidateArg(string? value, string paramName)
    {
        if (string.IsNullOrEmpty(value))
        {
            return string.Empty;
        }

        if (value.Any(char.IsControl))
        {
            throw new ArgumentException($"Argument '{paramName}' contains invalid control characters.", paramName);
        }

        return value;
    }

    private static ProcessStartInfo BuildProcessStartInfo(
        string fileName,
        IEnumerable<string> args,
        bool createNoWindow = false,
        ProcessWindowStyle? windowStyle = null)
    {
        var psi = new ProcessStartInfo
        {
            FileName = fileName,
            UseShellExecute = false,
            CreateNoWindow = createNoWindow
        };

        if (windowStyle.HasValue)
        {
            psi.WindowStyle = windowStyle.Value;
        }

        foreach (var arg in args)
        {
            psi.ArgumentList.Add(arg);
        }

        return psi;
    }

    private static string BuildWindowsCommandLine(string executablePath, IEnumerable<string> args)
    {
        return string.Join(" ", new[] { QuoteWindowsCommandLineArg(executablePath) }
            .Concat(args.Select(QuoteWindowsCommandLineArg)));
    }

    private static string QuoteWindowsCommandLineArg(string arg)
    {
        var sb = new StringBuilder();
        sb.Append('"');
        int backslashes = 0;

        foreach (char c in arg)
        {
            if (c == '\\')
            {
                backslashes++;
            }
            else if (c == '"')
            {
                sb.Append('\\', backslashes * 2 + 1);
                sb.Append('"');
                backslashes = 0;
            }
            else
            {
                if (backslashes > 0)
                {
                    sb.Append('\\', backslashes);
                    backslashes = 0;
                }
                sb.Append(c);
            }
        }

        if (backslashes > 0)
        {
            sb.Append('\\', backslashes * 2);
        }

        sb.Append('"');
        return sb.ToString();
    }
}
