using Microsoft.AspNetCore.SignalR.Client;
using Microsoft.Extensions.Logging;
using Zepwire.Agent.Interfaces;
using Zepwire.Shared.Models;
using Zepwire.Shared.Services;
using Zepwire.Shared.Utilities;
using System;
using System.Diagnostics;
using System.IO;
using System.Threading.Tasks;

namespace Zepwire.Agent.Services.MacOS;

public class AppLauncherMac : IAppLauncher
{
    private readonly ConnectionInfo _connectionInfo;
    private readonly ILogger<AppLauncherMac> _logger;

    private readonly string _primaryRcBinaryPath = "/Applications/Zepwire Agent.app/Contents/MacOS/Zepwire_Agent";

    public AppLauncherMac(
        IConfigService configService,
        ILogger<AppLauncherMac> logger)
    {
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
                Arguments = "-f \"%u %Su\" /dev/console",
                RedirectStandardOutput = true,
                RedirectStandardError = true,
                UseShellExecute = false,
                CreateNoWindow = true
            };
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

    private ProcessStartInfo BuildProcessStartInfo(string binaryPath, string arguments)
    {
        var (activeUser, activeUid) = GetActiveGuiUser();
        var isRoot = Environment.UserName == "root";

        if (isRoot && !string.IsNullOrEmpty(activeUser) && activeUid >= 500)
        {
            _logger.LogInformation("Launching remote process in GUI session of user '{User}' (UID {Uid})", activeUser, activeUid);
            var psi = new ProcessStartInfo
            {
                FileName = "/bin/launchctl",
                Arguments = $"asuser {activeUid} sudo -u \"{activeUser}\" \"{binaryPath}\" {arguments}",
                UseShellExecute = false
            };
            psi.Environment["USER"] = activeUser;
            psi.Environment["HOME"] = $"/Users/{activeUser}";
            return psi;
        }

        _logger.LogInformation("Launching remote process in root/system session (login window or console root).");
        return new ProcessStartInfo
        {
            FileName = binaryPath,
            Arguments = arguments,
            UseShellExecute = false
        };
    }

    public Task<int> LaunchChatService(string pipeName, string userConnectionId, string requesterName, string orgName, string orgId, HubConnection hubConnection)
    {
        try
        {
            var binaryPath = ResolveAgentBinaryPath();
            var subArgs = $"--mode Chat --host \"{_connectionInfo.Host}\" --pipe-name {pipeName} --requester-name \"{requesterName}\" --org-name \"{orgName}\" --org-id \"{orgId}\"";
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
            var subArgs = $"--mode Unattended --host \"{_connectionInfo.Host}\" --requester-name \"{requesterName}\" --org-name \"{orgName}\" --org-id \"{orgId}\" --session-id \"{sessionId}\" --access-key \"{accessKey}\"";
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
}
