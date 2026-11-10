using Microsoft.AspNetCore.SignalR.Client;
using Microsoft.Extensions.Logging;
using Zepwire.Agent.Interfaces;
using Zepwire.Shared.Models;
using Zepwire.Shared.Utilities;
using System;
using System.Diagnostics;
using System.IO;
using System.Runtime.Versioning;
using System.Security.Principal;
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
            if (WindowsIdentity.GetCurrent().IsSystem)
            {
                var result = Win32Interop.CreateInteractiveSystemProcess(
                    _rcBinaryPath +
                        $" --mode Chat" +
                        $" --host \"{_connectionInfo.Host}\"" +
                        $" --pipe-name {pipeName}" +
                        $" --requester-name \"{requesterName}\"" +
                        $" --org-name \"{orgName}\"" +
                        $" --org-id \"{orgId}\"",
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
                return Process.Start(_rcBinaryPath,
                    $" --mode Chat" +
                    $" --host \"{_connectionInfo.Host}\"" +
                    $" --requester-name \"{userConnectionId}\"" +
                    $" --org-name \"{orgName}\"" +
                    $" --org-id \"{orgId}\"" +
                    $" --pipe-name {pipeName}").Id;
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
            if (WindowsIdentity.GetCurrent().IsSystem)
            {
                var result = Win32Interop.CreateInteractiveSystemProcess(
                    _rcBinaryPath +
                        $" --mode Unattended" +
                        $" --host {_connectionInfo.Host}" +
                        $" --requester-name \"{requesterName}\"" +
                        $" --org-name \"{orgName}\"" +
                        $" --org-id \"{orgId}\"" +
                        $" --session-id \"{sessionId}\"" +
                        $" --access-key \"{accessKey}\"",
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
                var psi = new ProcessStartInfo
                {
                    FileName = _rcBinaryPath,
                    Arguments = $" --mode Unattended" +
                                $" --host {_connectionInfo.Host}" +
                                $" --requester-name \"{requesterName}\"" +
                                $" --org-name \"{orgName}\"" +
                                $" --org-id \"{orgId}\"" +
                                $" --session-id \"{sessionId}\"" +
                                $" --access-key \"{accessKey}\"",
                    UseShellExecute = false,
                    CreateNoWindow = true,
                    WindowStyle = ProcessWindowStyle.Hidden
                };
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
            if (WindowsIdentity.GetCurrent().IsSystem)
            {
                // Give a little time for session changing, etc.
                await Task.Delay(1000);

                var result = Win32Interop.CreateInteractiveSystemProcess(_rcBinaryPath +
                        $" --mode Unattended" +
                        $" --relaunch true" +
                        $" --host {_connectionInfo.Host}" +
                        $" --requester-name \"{requesterName}\"" +
                        $" --org-name \"{orgName}\"" +
                        $" --org-id \"{orgId}\"" +
                        $" --session-id \"{sessionId}\"" +
                        $" --access-key \"{accessKey}\"" +
                        $" --viewers {string.Join(",", viewerIds)}",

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
                var psi = new ProcessStartInfo
                {
                    FileName = _rcBinaryPath,
                    Arguments = $" --mode Unattended" +
                                $" --relaunch true" +
                                $" --host {_connectionInfo.Host}" +
                                $" --requester-name \"{requesterName}\"" +
                                $" --org-name \"{orgName}\"" +
                                $" --org-id \"{orgId}\"" +
                                $" --session-id \"{sessionId}\"" +
                                $" --access-key \"{accessKey}\"" +
                                $" --viewers {string.Join(",", viewerIds)}",
                    UseShellExecute = false,
                    CreateNoWindow = true,
                    WindowStyle = ProcessWindowStyle.Hidden
                };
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

            var trayArgs = $"--mode Tray --host \"{freshInfo.Host}\" --org-id \"{freshInfo.OrganizationID}\"";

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

                var result = Win32Interop.CreateInteractiveSystemProcess(
                    $"\"{_rcBinaryPath}\" {trayArgs}",
                    targetSessionId: -1,
                    hiddenWindow: false,
                    out _);
                if (!result)
                {
                    _logger.LogWarning("Failed to start Agent Tray via CreateInteractiveSystemProcess.");
                }
                else
                {
                    _logger.LogInformation("Successfully launched Agent Tray in session {SessionId}.", activeSessionId);
                }
            }
            else
            {
                Process.Start(new ProcessStartInfo
                {
                    FileName = _rcBinaryPath,
                    Arguments = trayArgs,
                    UseShellExecute = false
                });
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
}
