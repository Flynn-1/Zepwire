using Microsoft.AspNetCore.SignalR.Client;
using Microsoft.Extensions.Logging;
using Zepwire.Agent.Interfaces;
using Zepwire.Shared.Models;
using Zepwire.Shared.Services;
using Zepwire.Shared.Utilities;
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Threading.Tasks;

namespace Zepwire.Agent.Services.MacOS;

public class AppLauncherMac : IAppLauncher
{
    private readonly IConfigService _configService;
    private readonly ConnectionInfo _connectionInfo;
    private readonly ILogger<AppLauncherMac> _logger;

    private readonly string _primaryRcBinaryPath = "/Applications/Zepwire Agent.app/Contents/MacOS/Zepwire_Agent";
    private readonly string _trayBinaryPath = "/Library/Application Support/Zepwire/Tray/Zepwire Tray.app/Contents/MacOS/Zepwire_Tray";

    private string ResolveTrayBinaryPath()
    {
        if (File.Exists(_trayBinaryPath))
        {
            return _trayBinaryPath;
        }
        return ResolveAgentBinaryPath();
    }

    public AppLauncherMac(
        IConfigService configService,
        ILogger<AppLauncherMac> logger)
    {
        _configService = configService;
        _connectionInfo = configService.GetConnectionInfo();
        _logger = logger;
    }

    private string ResolveAgentBinaryPath()
    {
        if (File.Exists(_primaryRcBinaryPath))
        {
            return _primaryRcBinaryPath;
        }

        const string fallbackPath = "/Library/Application Support/Zepwire/Agent/Zepwire_Agent";
        if (File.Exists(fallbackPath))
        {
            return fallbackPath;
        }

        if (!string.IsNullOrEmpty(Environment.ProcessPath) && File.Exists(Environment.ProcessPath))
        {
            return Environment.ProcessPath;
        }

        return _primaryRcBinaryPath;
    }

    private (string user, int uid) GetActiveGuiUser()
    {
        try
        {
            var psi = new ProcessStartInfo
            {
                FileName = "/usr/bin/stat",
                RedirectStandardOutput = true,
                RedirectStandardError = true,
                UseShellExecute = false,
                CreateNoWindow = true
            };
            psi.ArgumentList.Add("-f");
            psi.ArgumentList.Add("%u %Su");
            psi.ArgumentList.Add("/dev/console");
            using var proc = Process.Start(psi);
            if (proc != null)
            {
                var output = proc.StandardOutput.ReadToEnd().Trim();
                proc.WaitForExit(2000);
                var parts = output.Split(' ', StringSplitOptions.RemoveEmptyEntries);
                if (parts.Length >= 2 && int.TryParse(parts[0], out var uid))
                {
                    var user = parts[1].Trim().Trim('"').Trim('\'');
                    if (uid >= 500 && user != "root" && user != "loginwindow" && user != "_securityagent" && user != "_mbsetupuser")
                    {
                        return (user, uid);
                    }
                }
            }
        }
        catch (Exception ex)
        {
            _logger.LogTrace(ex, "Could not determine active console user via stat.");
        }
        return (string.Empty, 0);
    }

    private ProcessStartInfo BuildProcessStartInfo(string binaryPath, IEnumerable<string> appArgs)
    {
        var (activeUser, activeUid) = GetActiveGuiUser();
        var isRoot = Environment.UserName == "root";

        if (isRoot && !string.IsNullOrEmpty(activeUser) && activeUid >= 500)
        {
            _logger.LogInformation("Launching remote process in GUI session of user '{User}' (UID {Uid})", activeUser, activeUid);
            var psi = new ProcessStartInfo
            {
                FileName = "/bin/launchctl",
                UseShellExecute = false
            };
            psi.ArgumentList.Add("asuser");
            psi.ArgumentList.Add(activeUid.ToString());
            psi.ArgumentList.Add("sudo");
            psi.ArgumentList.Add("-u");
            psi.ArgumentList.Add(activeUser);
            psi.ArgumentList.Add("/usr/bin/env");
            psi.ArgumentList.Add($"DOTNET_BUNDLE_EXTRACT_BASE_DIR=/Users/{activeUser}/Library/Caches/zepwire-bundle");
            psi.ArgumentList.Add(binaryPath);
            foreach (var arg in appArgs)
            {
                psi.ArgumentList.Add(arg);
            }
            psi.Environment["USER"] = activeUser;
            psi.Environment["HOME"] = $"/Users/{activeUser}";
            return psi;
        }

        _logger.LogInformation("Launching remote process in root/system session (login window or console root).");
        var directPsi = new ProcessStartInfo
        {
            FileName = binaryPath,
            UseShellExecute = false
        };
        foreach (var arg in appArgs)
        {
            directPsi.ArgumentList.Add(arg);
        }
        return directPsi;
    }

    public Task<int> LaunchChatService(string pipeName, string userConnectionId, string requesterName, string orgName, string orgId, HubConnection hubConnection)
    {
        try
        {
            var binaryPath = ResolveTrayBinaryPath();
            var connInfo = _configService.GetConnectionInfo() ?? _connectionInfo;
            var subArgs = new[]
            {
                "--mode", "Chat",
                "--host", ValidateArg(connInfo.Host, nameof(connInfo.Host)),
                "--pipe-name", ValidateArg(pipeName, nameof(pipeName)),
                "--requester-name", ValidateArg(requesterName, nameof(requesterName)),
                "--org-name", ValidateArg(orgName, nameof(orgName)),
                "--org-id", ValidateArg(orgId, nameof(orgId)),
                "--device-id", ValidateArg(connInfo.DeviceID, nameof(connInfo.DeviceID)),
                "--device-token", ValidateArg(connInfo.ServerVerificationToken, nameof(connInfo.ServerVerificationToken))
            };
            var psi = BuildProcessStartInfo(binaryPath, subArgs);
            var proc = Process.Start(psi);
            return Task.FromResult(proc?.Id ?? -1);
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Error while starting chat service on macOS.");
        }
        return Task.FromResult(-1);
    }

    public Task LaunchRemoteControl(int targetSessionId, string sessionId, string accessKey, string userConnectionId, string requesterName, string orgName, string orgId, HubConnection hubConnection)
    {
        try
        {
            var binaryPath = ResolveAgentBinaryPath();
            var subArgs = new[]
            {
                "--mode", "Unattended",
                "--host", ValidateArg(_connectionInfo.Host, nameof(_connectionInfo.Host)),
                "--requester-name", ValidateArg(requesterName, nameof(requesterName)),
                "--org-name", ValidateArg(orgName, nameof(orgName)),
                "--org-id", ValidateArg(orgId, nameof(orgId)),
                "--session-id", ValidateArg(sessionId, nameof(sessionId)),
                "--access-key", ValidateArg(accessKey, nameof(accessKey)),
                // F-08: desktop component authenticates to DesktopHub with the device token.
                "--device-token", ValidateArg(_connectionInfo.ServerVerificationToken, nameof(_connectionInfo.ServerVerificationToken))
            };
            var psi = BuildProcessStartInfo(binaryPath, subArgs);
            Process.Start(psi);
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Error while starting remote control on macOS.");
        }
        return Task.CompletedTask;
    }

    public void LaunchTray()
    {
        // Handled by LaunchAgent
    }

    public bool IsTrayRunning()
    {
        var processes = Process.GetProcessesByName("Zepwire_Tray");
        return processes.Length > 0;
    }

    public Task RestartScreenCaster(string[] viewerIds, string sessionId, string accessKey, string userConnectionId, string requesterName, string orgName, string orgId, HubConnection hubConnection, int targetSessionID = -1)
    {
        return LaunchRemoteControl(targetSessionID, sessionId, accessKey, userConnectionId, requesterName, orgName, orgId, hubConnection);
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
}
