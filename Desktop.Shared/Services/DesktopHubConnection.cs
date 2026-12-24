using Zepwire.Desktop.Shared.Abstractions;
using Zepwire.Desktop.Shared.Messages;
using Zepwire.Shared.Enums;
using Zepwire.Shared.Interfaces;
using Zepwire.Shared.Models;
using Bitbound.SimpleMessenger;
using Microsoft.AspNetCore.SignalR.Client;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Zepwire.Shared.Primitives;
using System.Collections.Concurrent;
using System.Diagnostics;
using System.Net.Http;
using Zepwire.Desktop.Native.Windows;
using Zepwire.Desktop.Shared.Enums;

namespace Zepwire.Desktop.Shared.Services;

public interface IDesktopHubConnection
{
    HubConnection? Connection { get; }
    HubConnectionState ConnectionState { get; }
    bool IsConnected { get; }

    Task<Result<TimeSpan>> CheckRoundtripLatency(string viewerConnectionId);
    Task<bool> Connect(TimeSpan timeout, CancellationToken cancellationToken);
    Task Disconnect();
    Task DisconnectAllViewers();
    Task DisconnectViewer(IViewer viewer, bool notifyViewer);
    void AuthorizeViewer(string viewerId);
    bool IsViewerAuthorized(string viewerId);
    Task<string> GetSessionID();
    Task NotifyRequesterUnattendedReady();
    Task NotifyViewersRelaunchedScreenCasterReady(string[] viewerIDs);
    Task SendAttendedSessionInfo(string machineName);

    Task SendConnectionFailedToViewers(List<string> viewerIDs);
    Task SendConnectionRequestDenied(string viewerID);
    Task SendDtoToViewer<T>(T dto, string viewerId);

    Task SendMessageToViewer(string viewerID, string message);
    Task<Result> SendUnattendedSessionInfo(string sessionId, string accessKey, string machineName, string requesterName, string organizationName);
}

public class DesktopHubConnection : IDesktopHubConnection, IDesktopHubClient
{
    private readonly IAppState _appState;
    private readonly ConcurrentDictionary<string, bool> _approvedViewers = new(StringComparer.Ordinal);

    // Pending media relay assignment from the server (set by RelayAssigned
    // callback, consumed by the next GetScreenCast/RequestScreenCast).
    private string? _pendingRelayUrl;
    private string? _pendingRelayToken;

    private readonly ILogger<DesktopHubConnection> _logger;
    private readonly IDtoMessageHandler _messageHandler;
    private readonly IRemoteControlAccessService _remoteControlAccessService;
    private readonly IServiceProvider _serviceProvider;

    public DesktopHubConnection(
        IDtoMessageHandler messageHandler,
        IServiceProvider serviceProvider,
        IAppState appState,
        IRemoteControlAccessService remoteControlAccessService,
        IMessenger messenger,
        ILogger<DesktopHubConnection> logger)
    {
        _messageHandler = messageHandler;
        _remoteControlAccessService = remoteControlAccessService;
        _serviceProvider = serviceProvider;
        _appState = appState;
        _logger = logger;

        messenger.Register<WindowsSessionEndingMessage>(this, HandleWindowsSessionEnding);
        messenger.Register<WindowsSessionSwitchedMessage>(this, HandleWindowsSessionChanged);
    }

    public HubConnection? Connection { get; private set; }
    public HubConnectionState ConnectionState => Connection?.State ?? HubConnectionState.Disconnected;
    public bool IsConnected => Connection?.State == HubConnectionState.Connected;

    public async Task<Result<TimeSpan>> CheckRoundtripLatency(string viewerConnectionId)
    {
        try
        {
            if (Connection is null)
            {
                return Result.Fail<TimeSpan>("Connection is not yet established.");
            }
            var sw = Stopwatch.StartNew();
            var result = await Connection.InvokeAsync<Result<string>>("PingViewer", viewerConnectionId);
            if (result.IsSuccess)
            {
                return Result.Ok(sw.Elapsed);
            }
            return Result.Fail<TimeSpan>("Latency check failed.");
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Failed to check latency.");
            return Result.Fail<TimeSpan>("An error occurred while checking latency.");
        }
    }

    public async Task<bool> Connect(TimeSpan timeout, CancellationToken cancellationToken)
    {
        try
        {
            _approvedViewers.Clear();
            if (Connection is not null)
            {
                await Connection.DisposeAsync();
            }

            var result = BuildConnection();
            if (!result.IsSuccess)
            {
                return false;
            }

            Connection = result.Value;

            ApplyConnectionHandlers(Connection);

            var sw = Stopwatch.StartNew();
            while (!cancellationToken.IsCancellationRequested)
            {
                try
                {
                    _logger.LogInformation("Connecting to server.");

                    await Connection.StartAsync(cancellationToken);

                    _logger.LogInformation("Connected to server.");

                    break;
                }
                catch (HttpRequestException ex)
                {
                    _logger.LogWarning("Failed to connect to server.  Status Code: {code}", ex.StatusCode);
                }
                catch (Exception ex)
                {
                    _logger.LogError(ex, "Error in hub connection.");
                }
                await Task.Delay(3_000, cancellationToken);

                if (sw.Elapsed > timeout)
                {
                    _logger.LogWarning("Timed out while trying to connect to desktop hub.");
                    return false;
                }
            }

            return true;
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Error while connecting to hub.");
            return false;
        }
    }

    public async Task Disconnect()
    {
        _approvedViewers.Clear();
        try
        {
            if (Connection is not null)
            {
                await Connection.StopAsync();
                await Connection.DisposeAsync();
            }
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Error disconnecting websocket.");
        }
    }

    public async Task Disconnect(string reason)
    {
        _logger.LogInformation("Disconnecting caster socket.  Reason: {reason}", reason);
        _approvedViewers.Clear();
        await DisconnectAllViewers();
    }

    public async Task DisconnectAllViewers()
    {
        foreach (var viewer in _appState.Viewers.Values)
        {
            await DisconnectViewer(viewer, true);
        }
    }

    public Task DisconnectViewer(IViewer viewer, bool notifyViewer)
    {
        _approvedViewers.TryRemove(viewer.ViewerConnectionId, out _);

        if (Connection is null)
        {
            return Task.CompletedTask;
        }

        viewer.DisconnectRequested = true;
        viewer.Dispose();
        return Connection.SendAsync("DisconnectViewer", viewer.ViewerConnectionId, notifyViewer);
    }

    public void AuthorizeViewer(string viewerId)
    {
        if (!string.IsNullOrWhiteSpace(viewerId))
        {
            _approvedViewers[viewerId] = true;
        }
    }

    public bool IsViewerAuthorized(string viewerId)
    {
        if (_appState.Mode == AppMode.Unattended)
        {
            return true;
        }

        return !string.IsNullOrWhiteSpace(viewerId) && _approvedViewers.ContainsKey(viewerId);
    }

    public Task GetScreenCast(
        string viewerId,
        string requesterName,
        bool notifyUser,
        Guid streamId)
    {
        if (!IsViewerAuthorized(viewerId))
        {
            _logger.LogWarning(
                "Rejecting unauthorized GetScreenCast request for viewer {ViewerId} in mode {Mode}.",
                viewerId,
                _appState.Mode);
            return Task.CompletedTask;
        }

        // We don't want to tie up the invocation from the server, so we'll
        // start this in a new task.
        _ = Task.Run(async () =>
        {
            try
            {
                using var screenCaster = _serviceProvider.GetRequiredService<IScreenCaster>();
                var (relayUrl, relayToken) = ConsumePendingRelayAssignment();
                await screenCaster.BeginScreenCasting(
                    new ScreenCastRequest()
                    {
                        NotifyUser = notifyUser,
                        ViewerId = viewerId,
                        RequesterName = requesterName,
                        StreamId = streamId,
                        RelayUrl = relayUrl,
                        RelayToken = relayToken
                    });
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Error while casting screen.");
            }
        });

        return Task.CompletedTask;
    }

    public async Task<string> GetSessionID()
    {
        if (Connection is null)
        {
            return string.Empty;
        }

        return await Connection.InvokeAsync<string>("GetSessionID");
    }

    public Task NotifyRequesterUnattendedReady()
    {
        if (Connection is null)
        {
            return Task.CompletedTask;
        }

        return Connection.SendAsync("NotifyRequesterUnattendedReady");
    }


    public Task NotifyViewersRelaunchedScreenCasterReady(string[] viewerIDs)
    {
        if (Connection is null)
        {
            return Task.CompletedTask;
        }

        return Connection.SendAsync("NotifyViewersRelaunchedScreenCasterReady", viewerIDs);
    }

    public async Task<PromptForAccessResult> PromptForAccess(RemoteControlAccessRequest accessRequest)
    {
        try
        {
            await SendMessageToViewer(accessRequest.ViewerConnectionId, "Asking user for permission");
            var result = await _remoteControlAccessService.PromptForAccess(
                accessRequest.RequesterDisplayName,
                accessRequest.OrganizationName);

            if (result == PromptForAccessResult.Accepted)
            {
                AuthorizeViewer(accessRequest.ViewerConnectionId);
            }

            return result;
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Error while applying connection handlers.");
            return PromptForAccessResult.Error;
        }
    }

    public Task RequestScreenCast(string viewerId, string requesterName, bool notifyUser, Guid streamId)
    {
        var (relayUrl, relayToken) = ConsumePendingRelayAssignment();
        _appState.InvokeScreenCastRequested(new ScreenCastRequest()
        {
            NotifyUser = notifyUser,
            ViewerId = viewerId,
            RequesterName = requesterName,
            StreamId = streamId,
            RelayUrl = relayUrl,
            RelayToken = relayToken
        });
        return Task.CompletedTask;
    }

    public Task SendAttendedSessionInfo(string machineName)
    {
        if (Connection is null)
        {
            return Task.CompletedTask;
        }

        return Connection.InvokeAsync("ReceiveAttendedSessionInfo", machineName);
    }

    public Task SendConnectionFailedToViewers(List<string> viewerIDs)
    {
        if (Connection is null)
        {
            return Task.CompletedTask;
        }

        return Connection.SendAsync("SendConnectionFailedToViewers", viewerIDs);
    }

    public Task SendConnectionRequestDenied(string viewerID)
    {
        if (Connection is null)
        {
            return Task.CompletedTask;
        }
        return Connection.SendAsync("SendConnectionRequestDenied", viewerID);
    }

    public async Task SendDtoToClient(byte[] dtoWrapper, string viewerConnectionId)
    {
        if (_appState.Viewers.TryGetValue(viewerConnectionId, out var viewer))
        {
            await _messageHandler.ParseMessage(viewer, dtoWrapper);
        }
    }

    public Task SendDtoToViewer<T>(T dto, string viewerId)
    {
        if (Connection is null)
        {
            return Task.CompletedTask;
        }

        var serializedDto = MessagePack.MessagePackSerializer.Serialize(dto);
        return Connection.SendAsync("SendDtoToViewer", serializedDto, viewerId);
    }

    public Task SendMessageToViewer(string viewerID, string message)
    {
        if (Connection is null)
        {
            return Task.CompletedTask;
        }

        return Connection.SendAsync("SendMessageToViewer", viewerID, message);
    }

    public async Task<Result> SendUnattendedSessionInfo(string unattendedSessionId, string accessKey, string machineName, string requesterName, string organizationName)
    {
        if (Connection is null)
        {
            return Result.Fail("Connection hasn't been made yet.");
        }

        return await Connection.InvokeAsync<Result>("ReceiveUnattendedSessionInfo", unattendedSessionId, accessKey, machineName, requesterName, organizationName);
    }

    public async Task ViewerDisconnected(string viewerId)
    {
        _approvedViewers.TryRemove(viewerId, out _);

        if (Connection is null)
        {
            return;
        }

        await Connection.SendAsync("DisconnectViewer", viewerId, false);
        if (_appState.Viewers.TryRemove(viewerId, out var viewer))
        {
            viewer.DisconnectRequested = true;
            viewer.Dispose();
        }
        _appState.InvokeViewerRemoved(viewerId);
    }

    public Task LaunchDiagnosticTool(string toolName, bool asSystem = true)
    {
        if (_appState.Mode != AppMode.Unattended && _approvedViewers.IsEmpty)
        {
            _logger.LogWarning(
                "Rejecting LaunchDiagnosticTool ({Tool}) without unattended mode or an active consented viewer session.",
                toolName);
            return Task.CompletedTask;
        }

        try
        {
            _logger.LogInformation("Launching diagnostic tool on desktop: {Tool} (AsSystem: {AsSystem})", toolName, asSystem);
            if (OperatingSystem.IsWindows())
            {
                var systemDir = Environment.GetFolderPath(Environment.SpecialFolder.System);
                var windowsDir = Environment.GetFolderPath(Environment.SpecialFolder.Windows);

                // 1. If requested as Current User, launch in the logged-in interactive user's security context
                if (!asSystem)
                {
                    try
                    {
                        var targetSessionId = (int)Process.GetCurrentProcess().SessionId;
                        string cmdToRun = toolName.ToLowerInvariant() switch
                        {
                            "cmd" or "terminal" => Path.Combine(systemDir, "cmd.exe"),
                            "powershell" => Path.Combine(systemDir, "WindowsPowerShell", "v1.0", "powershell.exe"),
                            "compmgmt" => Path.Combine(systemDir, "mmc.exe") + " " + Path.Combine(systemDir, "compmgmt.msc"),
                            "taskmgr" => Path.Combine(systemDir, "taskmgr.exe"),
                            "services" => Path.Combine(systemDir, "mmc.exe") + " " + Path.Combine(systemDir, "services.msc"),
                            "appwiz" or "programs" => Path.Combine(systemDir, "control.exe") + " appwiz.cpl",
                            "control" => Path.Combine(systemDir, "control.exe"),
                            "devmgmt" => Path.Combine(systemDir, "mmc.exe") + " " + Path.Combine(systemDir, "devmgmt.msc"),
                            "desk" or "display" => "explorer.exe ms-settings:display",
                            "eventvwr" => Path.Combine(systemDir, "mmc.exe") + " " + Path.Combine(systemDir, "eventvwr.msc"),
                            "explorer" => "explorer.exe",
                            "diskmgmt" or "filesystem" => Path.Combine(systemDir, "mmc.exe") + " " + Path.Combine(systemDir, "diskmgmt.msc"),
                            "firewall" => Path.Combine(systemDir, "control.exe") + " firewall.cpl",
                            "gpedit" => Path.Combine(systemDir, "mmc.exe") + " " + Path.Combine(systemDir, "gpedit.msc"),
                            "nslookup" => Path.Combine(systemDir, "cmd.exe") + " /k nslookup",
                            "ncpa" or "network" => Path.Combine(systemDir, "control.exe") + " ncpa.cpl",
                            "perfmon" => Path.Combine(systemDir, "perfmon.exe"),
                            "regedit" or "registry" => Path.Combine(windowsDir, "regedit.exe"),
                            "run" => "explorer.exe Shell:::{2559a1f3-21d7-11d4-bdaf-00c04f60b9f0}",
                            "msinfo32" or "systeminfo" => Path.Combine(systemDir, "msinfo32.exe"),
                            "sysdm" or "systemprops" => Path.Combine(systemDir, "control.exe") + " sysdm.cpl",
                            "resmon" => Path.Combine(systemDir, "resmon.exe"),
                            "cleanmgr" => Path.Combine(systemDir, "cleanmgr.exe"),
                            "flushdns" => Path.Combine(systemDir, "cmd.exe") + " /k ipconfig /flushdns",
                            "ipconfig" => Path.Combine(systemDir, "cmd.exe") + " /k ipconfig /all",
                            "windowsupdate" => "explorer.exe ms-settings:windowsupdate",
                            _ => string.Empty
                        };

                        if (string.IsNullOrEmpty(cmdToRun))
                        {
                            _logger.LogWarning("Refused to launch unknown diagnostic tool: {Tool}", toolName);
                            return Task.CompletedTask;
                        }

                        if (Win32Interop.CreateInteractiveUserProcess(cmdToRun, targetSessionId, false, out _))
                        {
                            _logger.LogInformation("Successfully launched {Tool} as CURRENT USER in session {Session}", toolName, targetSessionId);
                            return Task.CompletedTask;
                        }
                    }
                    catch (Exception ex)
                    {
                        _logger.LogWarning(ex, "Could not launch {Tool} as current user, falling back to standard launch", toolName);
                    }
                }

                // 2. Elevated / System launch (or fallback)
                ProcessStartInfo? psi = toolName.ToLowerInvariant() switch
                {
                    "cmd" or "terminal" => new ProcessStartInfo(Path.Combine(systemDir, "cmd.exe"), "/k cd /d " + systemDir)
                    {
                        UseShellExecute = true,
                        WorkingDirectory = systemDir
                    },
                    "powershell" => new ProcessStartInfo(Path.Combine(systemDir, "WindowsPowerShell", "v1.0", "powershell.exe"), "-NoExit -Command \"Set-Location '" + systemDir + "'\"")
                    {
                        UseShellExecute = true,
                        WorkingDirectory = systemDir
                    },
                    "compmgmt" => new ProcessStartInfo(Path.Combine(systemDir, "compmgmt.msc")) { UseShellExecute = true },
                    "taskmgr" => new ProcessStartInfo(Path.Combine(systemDir, "taskmgr.exe")) { UseShellExecute = true },
                    "services" => new ProcessStartInfo(Path.Combine(systemDir, "services.msc")) { UseShellExecute = true },
                    "appwiz" or "programs" => new ProcessStartInfo(Path.Combine(systemDir, "control.exe"), "appwiz.cpl") { UseShellExecute = true },
                    "control" => new ProcessStartInfo(Path.Combine(systemDir, "control.exe")) { UseShellExecute = true },
                    "devmgmt" => new ProcessStartInfo(Path.Combine(systemDir, "devmgmt.msc")) { UseShellExecute = true },
                    "desk" or "display" => new ProcessStartInfo("explorer.exe", "ms-settings:display") { UseShellExecute = true },
                    "eventvwr" => new ProcessStartInfo(Path.Combine(systemDir, "eventvwr.msc")) { UseShellExecute = true },
                    "explorer" => new ProcessStartInfo("explorer.exe") { UseShellExecute = true },
                    "diskmgmt" or "filesystem" => new ProcessStartInfo(Path.Combine(systemDir, "diskmgmt.msc")) { UseShellExecute = true },
                    "firewall" => new ProcessStartInfo(Path.Combine(systemDir, "control.exe"), "firewall.cpl") { UseShellExecute = true },
                    "gpedit" => new ProcessStartInfo(Path.Combine(systemDir, "gpedit.msc")) { UseShellExecute = true },
                    "nslookup" => new ProcessStartInfo(Path.Combine(systemDir, "cmd.exe"), "/k nslookup") { UseShellExecute = true, WorkingDirectory = systemDir },
                    "ncpa" or "network" => new ProcessStartInfo(Path.Combine(systemDir, "control.exe"), "ncpa.cpl") { UseShellExecute = true },
                    "perfmon" => new ProcessStartInfo(Path.Combine(systemDir, "perfmon.exe")) { UseShellExecute = true },
                    "regedit" or "registry" => new ProcessStartInfo(Path.Combine(windowsDir, "regedit.exe")) { UseShellExecute = true },
                    "run" => new ProcessStartInfo("explorer.exe", "Shell:::{2559a1f3-21d7-11d4-bdaf-00c04f60b9f0}") { UseShellExecute = true },
                    "msinfo32" or "systeminfo" => new ProcessStartInfo(Path.Combine(systemDir, "msinfo32.exe")) { UseShellExecute = true },
                    "sysdm" or "systemprops" => new ProcessStartInfo(Path.Combine(systemDir, "control.exe"), "sysdm.cpl") { UseShellExecute = true },
                    "resmon" => new ProcessStartInfo(Path.Combine(systemDir, "resmon.exe")) { UseShellExecute = true },
                    "cleanmgr" => new ProcessStartInfo(Path.Combine(systemDir, "cleanmgr.exe")) { UseShellExecute = true },
                    "flushdns" => new ProcessStartInfo(Path.Combine(systemDir, "cmd.exe"), "/k ipconfig /flushdns") { UseShellExecute = true, WorkingDirectory = systemDir },
                    "ipconfig" => new ProcessStartInfo(Path.Combine(systemDir, "cmd.exe"), "/k ipconfig /all") { UseShellExecute = true, WorkingDirectory = systemDir },
                    "windowsupdate" => new ProcessStartInfo("explorer.exe", "ms-settings:windowsupdate") { UseShellExecute = true },
                    "lock" => new ProcessStartInfo(Path.Combine(systemDir, "rundll32.exe"), "user32.dll,LockWorkStation") { UseShellExecute = true },
                    "logoff" => new ProcessStartInfo(Path.Combine(systemDir, "shutdown.exe"), "/l") { UseShellExecute = true },
                    "shutdown" => new ProcessStartInfo(Path.Combine(systemDir, "shutdown.exe"), "/s /t 0") { UseShellExecute = true },
                    "restart" or "reboot" => new ProcessStartInfo(Path.Combine(systemDir, "shutdown.exe"), "/r /t 0") { UseShellExecute = true },
                    "safeboot" => new ProcessStartInfo(Path.Combine(systemDir, "cmd.exe"), "/c bcdedit /set {current} safeboot minimal & shutdown /r /t 0") { UseShellExecute = true },
                    "sleep" => new ProcessStartInfo(Path.Combine(systemDir, "rundll32.exe"), "powrprof.dll,SetSuspendState 0,1,0") { UseShellExecute = true },
                    "hibernate" => new ProcessStartInfo(Path.Combine(systemDir, "shutdown.exe"), "/h") { UseShellExecute = true },
                    _ => null
                };
                if (psi is null)
                {
                    _logger.LogWarning("Refused to launch unknown elevated diagnostic tool: {Tool}", toolName);
                    return Task.CompletedTask;
                }
                if (psi != null)
                {
                    try
                    {
                        Process.Start(psi);
                    }
                    catch
                    {
                        psi.UseShellExecute = false;
                        Process.Start(psi);
                    }
                }
            }
            else if (OperatingSystem.IsMacOS())
            {
                switch (toolName.ToLowerInvariant())
                {
                    case "cmd" or "terminal" or "powershell":
                        Process.Start("open", "-a Terminal");
                        break;
                    case "taskmgr" or "resmon" or "perfmon":
                        Process.Start("open", "-a \"Activity Monitor\"");
                        break;
                    case "explorer":
                        Process.Start("open", ".");
                        break;
                    case "lock":
                        Process.Start("pmset", "displaysleepnow");
                        break;
                    case "shutdown":
                        Process.Start("osascript", "-e 'tell app \"System Events\" to shut down'");
                        break;
                    case "restart" or "reboot":
                        Process.Start("osascript", "-e 'tell app \"System Events\" to restart'");
                        break;
                }
            }
            else if (OperatingSystem.IsLinux())
            {
                switch (toolName.ToLowerInvariant())
                {
                    case "cmd" or "terminal" or "powershell":
                        var terminals = new[] { "x-terminal-emulator", "gnome-terminal", "konsole", "xterm" };
                        foreach (var term in terminals)
                        {
                            try { Process.Start(new ProcessStartInfo(term) { UseShellExecute = true }); break; } catch { }
                        }
                        break;
                    case "taskmgr" or "resmon" or "perfmon":
                        try { Process.Start(new ProcessStartInfo("gnome-system-monitor") { UseShellExecute = true }); } catch { }
                        break;
                    case "explorer":
                        try { Process.Start(new ProcessStartInfo("nautilus") { UseShellExecute = true }); } catch { }
                        break;
                    case "lock":
                        try { Process.Start(new ProcessStartInfo("xdg-screensaver", "lock") { UseShellExecute = true }); } catch { }
                        break;
                    case "shutdown":
                        try { Process.Start(new ProcessStartInfo("shutdown", "-h now") { UseShellExecute = true }); } catch { }
                        break;
                    case "restart" or "reboot":
                        try { Process.Start(new ProcessStartInfo("shutdown", "-r now") { UseShellExecute = true }); } catch { }
                        break;
                }
            }
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Failed to launch diagnostic tool {Tool} on desktop.", toolName);
        }
        return Task.CompletedTask;
    }

    private void ApplyConnectionHandlers(HubConnection connection)
    {
        connection.Closed += (ex) =>
        {
            _approvedViewers.Clear();
            _logger.LogWarning(ex, "Connection closed.");
            return Task.CompletedTask;
        };

        // TODO: Replace parameters with singular DTOs for both client and server methods.
        connection.On<string>(nameof(Disconnect), Disconnect);
        connection.On<string, string, bool, Guid>(nameof(GetScreenCast), GetScreenCast);
        connection.On<string, string, bool, Guid>(nameof(RequestScreenCast), RequestScreenCast);
        connection.On<byte[], string>(nameof(SendDtoToClient), SendDtoToClient);
        connection.On<string>(nameof(ViewerDisconnected), ViewerDisconnected);
        connection.On<RemoteControlAccessRequest, PromptForAccessResult>(nameof(PromptForAccess), PromptForAccess);
        connection.On<string, bool>(nameof(LaunchDiagnosticTool), LaunchDiagnosticTool);
        connection.On<string, string>(nameof(RelayAssigned), RelayAssigned);
        connection.On<string>(nameof(MediaKeyWrapped), MediaKeyWrapped);
        connection.On<string>(nameof(SetCaptureEngine), SetCaptureEngine);
        connection.On<string>(nameof(SetVideoCodec), SetVideoCodec);
    }

    public async Task SetCaptureEngine(string engine)
    {
        foreach (var viewer in _appState.Viewers.Values)
        {
            try
            {
                if (viewer.Capturer.SetCaptureEngine(engine))
                {
                    var metrics = new Zepwire.Shared.Models.Dtos.SessionMetricsDto(
                        Math.Round(viewer.CurrentMbps, 2),
                        viewer.CurrentFps,
                        viewer.RoundTripLatency.TotalMilliseconds,
                        viewer.Capturer.IsGpuAccelerated,
                        viewer.Capturer.CaptureEngineName,
                        viewer.Capturer.VideoCodecName);
                    await viewer.SendSessionMetrics(metrics);
                }
            }
            catch (Exception ex)
            {
                _logger.LogWarning(ex, "Failed to switch capture engine to {Engine}.", engine);
            }
        }
    }

    public async Task SetVideoCodec(string codec)
    {
        foreach (var viewer in _appState.Viewers.Values)
        {
            try
            {
                if (viewer.Capturer.SetVideoCodec(codec))
                {
                    var metrics = new Zepwire.Shared.Models.Dtos.SessionMetricsDto(
                        Math.Round(viewer.CurrentMbps, 2),
                        viewer.CurrentFps,
                        viewer.RoundTripLatency.TotalMilliseconds,
                        viewer.Capturer.IsGpuAccelerated,
                        viewer.Capturer.CaptureEngineName,
                        viewer.Capturer.VideoCodecName);
                    await viewer.SendSessionMetrics(metrics);
                }
            }
            catch (Exception ex)
            {
                _logger.LogWarning(ex, "Failed to switch video codec to {Codec}.", codec);
            }
        }
    }

    public Task RelayAssigned(string relayUrl, string token)
    {
        _pendingRelayUrl = relayUrl;
        _pendingRelayToken = token;
        _logger.LogInformation("Media relay assigned: {RelayUrl}", relayUrl);
        return Task.CompletedTask;
    }

    public Task MediaKeyWrapped(string wrappedKeyBase64)
    {
        // Route to the (single) active viewer streaming this session.
        foreach (var viewer in _appState.Viewers.Values)
        {
            viewer.SetMediaKey(wrappedKeyBase64);
            break;
        }

        return Task.CompletedTask;
    }

    private (string? Url, string? Token) ConsumePendingRelayAssignment()
    {
        var assignment = (_pendingRelayUrl, _pendingRelayToken);
        _pendingRelayUrl = null;
        _pendingRelayToken = null;
        return assignment;
    }

    private Result<HubConnection> BuildConnection()
    {
        try
        {
            if (!Uri.TryCreate(_appState.Host, UriKind.Absolute, out _))
            {
                return Result.Fail<HubConnection>("Invalid server URI.");
            }

            var host = _appState.Host.Trim().TrimEnd('/');
            if (Uri.TryCreate(host, UriKind.Absolute, out var hostUri))
            {
                if (hostUri.Scheme.Equals("http", StringComparison.OrdinalIgnoreCase) && hostUri.Port == 5001)
                {
                    _logger.LogWarning("Host was set to http with port 5001. Port 5001 is HTTPS on Zepwire Server; automatically switching to https://{Host}:5001", hostUri.Host);
                    host = $"https://{hostUri.Host}:5001";
                }
            }

            var builder = _serviceProvider.GetRequiredService<IHubConnectionBuilder>();

            var connection = builder
                .WithUrl($"{host}/hubs/desktop", options =>
                {
                    options.Headers.Add("ngrok-skip-browser-warning", "true");
                    // F-08: authenticate to DesktopHub with the device verification
                    // token supplied by the agent at launch.
                    if (!string.IsNullOrWhiteSpace(_appState.DeviceToken))
                    {
                        options.Headers[Zepwire.Shared.AppConstants.DeviceVerificationTokenHeaderName] = _appState.DeviceToken;
                    }
                    options.HttpMessageHandlerFactory = handler =>
                    {
                        if (handler is HttpClientHandler clientHandler)
                        {
#if DEBUG
                            clientHandler.ServerCertificateCustomValidationCallback = HttpClientHandler.DangerousAcceptAnyServerCertificateValidator;
#endif
                        }
                        return handler;
                    };
                    options.WebSocketConfiguration = sockets =>
                    {
#if DEBUG
                        sockets.RemoteCertificateValidationCallback = (sender, cert, chain, errors) => true;
#endif
                    };
                })
                .AddMessagePackProtocol()
                .WithAutomaticReconnect(new RetryPolicy())
                .Build();
            return Result.Ok(connection);
        }
        catch (Exception ex)
        {
            return Result.Fail<HubConnection>(ex);
        }
    }

    private async Task HandleWindowsSessionChanged(object subscriber, WindowsSessionSwitchedMessage message)
    {
        try
        {
            if (Connection is null)
            {
                return;
            }

            await Connection.SendAsync("NotifySessionChanged", message.Reason, message.SessionId);

        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Error while notifying of session change.");
        }
    }

    private async Task HandleWindowsSessionEnding(object subscriber, WindowsSessionEndingMessage message)
    {
        try
        {
            if (Connection is null)
            {
                return;
            }

            await Connection.SendAsync("NotifySessionEnding", message.Reason);

        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Error while notifying of session ending.");
        }
    }
    private class RetryPolicy : IRetryPolicy
    {
        public TimeSpan? NextRetryDelay(RetryContext retryContext)
        {
            return TimeSpan.FromSeconds(3);
        }
    }
}
