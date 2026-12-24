using Zepwire.Server.Enums;
using Zepwire.Server.Filters;
using Zepwire.Server.Models;
using Zepwire.Server.Models.Messages;
using Zepwire.Server.Services;
using Zepwire.Shared.Enums;
using Zepwire.Shared.Interfaces;
using Zepwire.Shared.Models;
using Zepwire.Shared.Utilities;
using Bitbound.SimpleMessenger;
using System.Collections.Concurrent;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.SignalR;
using Zepwire.Server.Auth;

namespace Zepwire.Server.Hubs;

[Authorize]
public class ViewerHub : Hub<IViewerHubClient>
{
    private readonly IHubContext<DesktopHub, IDesktopHubClient> _desktopHub;
    private readonly IHubContext<AgentHub, IAgentHubClient> _agentHub;
    private readonly IDataService _dataService;
    private readonly ISessionRecordingSink _sessionRecordingSink;
    private readonly IRemoteControlSessionCache _desktopSessionCache;
    private readonly ILogger<ViewerHub> _logger;
    private readonly IDesktopStreamCache _streamCache;
    private readonly IAgentHubSessionCache _agentSessionCache;
    private readonly IExpiringTokenService _expiringTokenService;
    private readonly ITenantContext _tenantContext;
    private readonly IServerInstanceInfo _instanceInfo;
    private readonly Zepwire.Server.Services.Relay.IRelaySelectionService _relaySelection;
    private readonly Zepwire.Server.Services.Relay.IRelayTokenMinter _relayTokens;
    private readonly Zepwire.Server.Services.Relay.IRelayRegistryReader _relayRegistry;

    public ViewerHub(
        IRemoteControlSessionCache desktopSessionCache,
        IDesktopStreamCache streamCache,
        IHubContext<AgentHub, IAgentHubClient> agentHub,
        IHubContext<DesktopHub, IDesktopHubClient> desktopHub,
        ISessionRecordingSink sessionRecordingSink,
        IDataService dataService,
        IAgentHubSessionCache agentSessionCache,
        IExpiringTokenService expiringTokenService,
        ILogger<ViewerHub> logger,
        ITenantContext tenantContext,
        IServerInstanceInfo instanceInfo,
        Zepwire.Server.Services.Relay.IRelaySelectionService relaySelection,
        Zepwire.Server.Services.Relay.IRelayTokenMinter relayTokens,
        Zepwire.Server.Services.Relay.IRelayRegistryReader relayRegistry)
    {
        _desktopSessionCache = desktopSessionCache;
        _streamCache = streamCache;
        _desktopHub = desktopHub;
        _agentHub = agentHub;
        _dataService = dataService;
        _sessionRecordingSink = sessionRecordingSink;
        _agentSessionCache = agentSessionCache;
        _expiringTokenService = expiringTokenService;
        _logger = logger;
        _tenantContext = tenantContext;
        _instanceInfo = instanceInfo;
        _relaySelection = relaySelection;
        _relayTokens = relayTokens;
        _relayRegistry = relayRegistry;
    }

    /// <summary>
    /// Returns the base URLs of currently registered media relays so the
    /// viewer can measure round-trip latency to each before joining.
    /// Empty when no relays are configured (direct streaming fallback).
    /// </summary>
    public async Task<string[]> GetRelayCandidates()
    {
        if (!_relayTokens.IsEnabled)
        {
            return [];
        }

        var relays = await _relayRegistry.GetRelaysAsync();
        return relays.Where(r => !r.Draining).Select(r => r.Url).ToArray();
    }

    /// <summary>Stores viewer-measured relay latencies for selection at join time.</summary>
    public void ReportRelayLatencies(string sessionId, Dictionary<string, long> rttByRelayUrl)
    {
        if (string.IsNullOrWhiteSpace(sessionId) || rttByRelayUrl is null || rttByRelayUrl.Count == 0)
        {
            return;
        }

        if (_desktopSessionCache.TryGetValue(sessionId, out var session))
        {
            session.ViewerRelayRtts = new Dictionary<string, long>(rttByRelayUrl);
        }
    }

    /// <summary>
    /// Forwards the viewer's wrapped media encryption key to the desktop
    /// endpoint so it can unwrap the session key and encrypt media frames.
    /// </summary>
    public async Task SendWrappedMediaKey(string sessionId, string wrappedKeyBase64)
    {
        if (string.IsNullOrWhiteSpace(sessionId) || string.IsNullOrWhiteSpace(wrappedKeyBase64))
        {
            return;
        }

        if (_desktopSessionCache.TryGetValue(sessionId, out var session) &&
            !string.IsNullOrWhiteSpace(session.DesktopConnectionId))
        {
            await _desktopHub.Clients.Client(session.DesktopConnectionId).MediaKeyWrapped(wrappedKeyBase64);
        }
    }

    /// <summary>
    /// Returns the advertised base URL of the instance hosting this
    /// session's live desktop stream when that instance is not this one;
    /// empty string when the stream is (or will be) served here. The
    /// viewer client reconnects to the returned URL and re-joins.
    /// </summary>
    public Task<string> GetStreamOwnerUrl(string sessionId)
    {
        if (string.IsNullOrWhiteSpace(sessionId) ||
            !_desktopSessionCache.TryGetValue(sessionId, out var session) ||
            string.IsNullOrWhiteSpace(session.StreamOwnerInstanceId) ||
            string.Equals(session.StreamOwnerInstanceId, _instanceInfo.InstanceId, StringComparison.Ordinal) ||
            string.IsNullOrWhiteSpace(session.StreamOwnerUrl))
        {
            return Task.FromResult(string.Empty);
        }

        return Task.FromResult(session.StreamOwnerUrl);
    }

    // FU4: SignalR hub instances are transient per invocation, so an
    // AsyncLocal scope set in OnConnectedAsync does not reliably persist to
    // later invocations on the same connection. Instead the resolved tenant
    // is cached in Context.Items (the same per-connection store SessionInfo
    // uses) and re-applied via BeginScope at the start of each hub method.
    private const string TenantResolutionItemKey = "TenantResolution";

    // Resolves (and caches in Context.Items) the tenant for this connection.
    // Returns null for unauthenticated callers. On resolution failure or an
    // unresolvable user the connection is aborted (fail-closed, mirroring
    // TenantContextMiddleware's 403) and an Unresolvable resolution returned.
    private async Task<TenantResolution?> ResolveTenantAsync()
    {
        if (Context.User?.Identity?.IsAuthenticated != true)
        {
            return null;
        }

        if (Context.Items.TryGetValue(TenantResolutionItemKey, out var cached) && cached is TenantResolution cachedResolution)
        {
            return cachedResolution;
        }

        var httpContext = Context.GetHttpContext();
        string? orgHeader = null;
        if (httpContext != null &&
            httpContext.Request.Headers.TryGetValue("X-OrganizationId", out var header) &&
            !string.IsNullOrWhiteSpace(header))
        {
            orgHeader = header.ToString();
        }

        TenantResolution resolution;
        try
        {
            resolution = await TenantResolver.ResolveAsync(Context.User, orgHeader, _dataService);
        }
        catch (Exception ex)
        {
            _logger.LogWarning(ex, "ViewerHub: failed to resolve tenant for user {UserName}; rejecting invocation.", Context.User.Identity?.Name);
            Context.Abort();
            return new TenantResolution(TenantResolutionKind.Unresolvable, null);
        }

        Context.Items[TenantResolutionItemKey] = resolution;

        if (resolution.Kind == TenantResolutionKind.Unresolvable)
        {
            _logger.LogWarning("ViewerHub: authenticated user {UserName} could not be resolved to an organization; aborting connection.", Context.User.Identity?.Name);
            Context.Abort();
        }

        return resolution;
    }

    // Applies the resolved tenant scope. This MUST be called synchronously in
    // the caller's own async flow (not inside an awaited callee): an AsyncLocal
    // set inside an awaited method does not flow back to the caller's
    // continuation, whose ExecutionContext was captured at the await point.
    // Usage per hub method: using var tenantScope = BeginTenantScope(await ResolveTenantAsync());
    private IDisposable? BeginTenantScope(TenantResolution? resolution)
    {
        if (resolution == null || resolution.Value.Kind != TenantResolutionKind.Scoped)
        {
            return null;
        }

        return _tenantContext.BeginScope(resolution.Value.OrganizationId);
    }

    private async Task<bool> CallerHasPermissionAsync(string permissionId)
    {
        if (Context.User?.Identity?.IsAuthenticated != true)
        {
            return false;
        }

        var userId = Context.UserIdentifier ?? Context.User.FindFirst(System.Security.Claims.ClaimTypes.NameIdentifier)?.Value;
        Zepwire.Shared.Entities.ZepwireUser? user = null;
        if (!string.IsNullOrWhiteSpace(userId))
        {
            var res = await _dataService.GetUserById(userId);
            if (res.IsSuccess) user = res.Value;
        }
        if (user is null && !string.IsNullOrWhiteSpace(Context.User.Identity.Name))
        {
            var res = await _dataService.GetUserByName(Context.User.Identity.Name);
            if (res.IsSuccess) user = res.Value;
        }
        if (user is null) return false;
        if (user.IsServerAdmin) return true;

        var role = PermissionResolver.ResolveEffectiveRole(user);
        var config = await _dataService.GetRolePermissions();
        var perms = PermissionResolver.ResolvePermissions(role, isServerAdmin: false, config);
        return perms.Contains(permissionId);
    }

    private async Task<bool> CallerHasAccessToDeviceAsync(string deviceId)
    {
        if (string.IsNullOrWhiteSpace(deviceId))
        {
            return false;
        }

        if (Context.User?.Identity?.IsAuthenticated != true)
        {
            return false;
        }

        var userId = Context.UserIdentifier ?? Context.User.FindFirst(System.Security.Claims.ClaimTypes.NameIdentifier)?.Value;
        if (!string.IsNullOrWhiteSpace(userId) && _dataService.DoesUserHaveAccessToDevice(deviceId, userId))
        {
            return true;
        }

        var username = Context.User.Identity.Name;
        if (!string.IsNullOrWhiteSpace(username))
        {
            var userResult = await _dataService.GetUserByName(username);
            if (userResult.IsSuccess && userResult.Value != null)
            {
                return _dataService.DoesUserHaveAccessToDevice(deviceId, userResult.Value);
            }
        }

        return false;
    }

    private string RequesterDisplayName
    {
        get
        {
            if (Context.Items.TryGetValue(nameof(RequesterDisplayName), out var result) &&
                result is string requesterName)
            {
                return requesterName;
            }
            return string.Empty;
        }
        set
        {
            Context.Items[nameof(RequesterDisplayName)] = value;
        }
    }

    private RemoteControlSession SessionInfo
    {
        get
        {
            if (Context.Items.TryGetValue(nameof(SessionInfo), out var result) &&
                result is RemoteControlSession session)
            {
                return session;
            }

            var newSession = new RemoteControlSession();
            Context.Items[nameof(SessionInfo)] = newSession;
            return newSession;
        }
        set
        {
            Context.Items[nameof(SessionInfo)] = value;
        }
    }

    public async Task<Result> ChangeWindowsSession(int targetWindowsSession)
    {
        using var tenantScope = BeginTenantScope(await ResolveTenantAsync());
        try
        {
            if (string.IsNullOrWhiteSpace(SessionInfo?.DeviceId) || !await CallerHasAccessToDeviceAsync(SessionInfo.DeviceId))
            {
                _logger.LogWarning("Unauthorized attempt to change Windows session for device {DeviceId}.", SessionInfo?.DeviceId);
                return Result.Fail("Access denied to target device.");
            }

            if (SessionInfo.Mode != RemoteControlMode.Unattended)
            {
                return Result.Fail("Only available in unattended mode.");
            }

            SessionInfo.RemoveViewer(Context.ConnectionId);
            await _desktopHub.Clients
                .Client(SessionInfo.DesktopConnectionId)
                .ViewerDisconnected(Context.ConnectionId);

            SessionInfo = SessionInfo.CreateNew();
            _desktopSessionCache.AddOrUpdate($"{SessionInfo.UnattendedSessionId}", SessionInfo);

            await _agentHub.Clients
                .Client(SessionInfo.AgentConnectionId)
                .ChangeWindowsSession(
                    Context.ConnectionId,
                    $"{SessionInfo.UnattendedSessionId}",
                    SessionInfo.AccessKey,
                    SessionInfo.UserConnectionId,
                    SessionInfo.RequesterUserName,
                    SessionInfo.OrganizationName,
                    SessionInfo.OrganizationId,
                    targetWindowsSession);

            return Result.Ok();
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Error while changing Windows session.");
            return Result.Fail("An error occurred while changing Windows session.");
        }
    }

    public async Task ExecuteCommandOnAgent(string deviceId, ScriptingShell shell, string command, bool runAsSystem = true)
    {
        using var tenantScope = BeginTenantScope(await ResolveTenantAsync());
        var userId = Context.User?.FindFirst(System.Security.Claims.ClaimTypes.NameIdentifier)?.Value;
        if (string.IsNullOrWhiteSpace(userId) || Context.User?.Identity?.IsAuthenticated != true)
        {
            _logger.LogWarning("Terminal command rejected: anonymous or unauthenticated caller {connId}.", Context.ConnectionId);
            await Clients.Client(Context.ConnectionId).TerminalOutput(
                "ERROR: Authentication required. You must be authenticated to execute commands.", "text-danger");
            return;
        }

        var userResult = await _dataService.GetUserById(userId);
        if (!userResult.IsSuccess || userResult.Value == null)
        {
            _logger.LogWarning("Terminal command rejected: user record {userId} not found.", userId);
            await Clients.Client(Context.ConnectionId).TerminalOutput(
                "ERROR: Access denied. User account not found.", "text-danger");
            return;
        }

        if (userResult.Value.IsL1Technician)
        {
            _logger.LogWarning("Terminal command rejected: User {username} is an L1 Technician and lacks execution rights.", userResult.Value.UserName);
            await Clients.Client(Context.ConnectionId).TerminalOutput(
                "ERROR: Execution denied. L1 Technicians are restricted from executing commands.", "text-danger");
            return;
        }

        if (!await CallerHasPermissionAsync("scripts:run"))
        {
            await Clients.Client(Context.ConnectionId).TerminalOutput(
                "ERROR: Permission denied. 'scripts:run' permission is required.", "text-danger");
            return;
        }

        if (!_dataService.DoesUserHaveAccessToDevice(deviceId, userId))
        {
            _logger.LogWarning("Terminal command rejected: unauthorized user {userId} for device ID: {deviceId}.", userId, deviceId);
            await Clients.Client(Context.ConnectionId).TerminalOutput(
                "ERROR: Access denied. User does not have access to target device.", "text-danger");
            return;
        }

        if (!_agentSessionCache.TryGetConnectionId(deviceId, out var connectionId))
        {
            _logger.LogInformation("Terminal command received for offline device {deviceId}. Queueing for auto-execution when device comes online.", deviceId);
            var deviceResult = await _dataService.GetDevice(deviceId);
            var orgId = deviceResult.IsSuccess ? deviceResult.Value.OrganizationID : string.Empty;
            var senderUser = !string.IsNullOrWhiteSpace(userResult.Value.Email)
                ? userResult.Value.Email
                : (Context.User?.Identity?.Name ?? "Technician");

            await _dataService.QueueCommand(deviceId, orgId, shell, command, senderUser, Context.ConnectionId, runAsSystem);

            await Clients.Client(Context.ConnectionId).TerminalOutput(
                "[QUEUED] Device is currently offline. Command has been queued and will automatically execute as soon as the agent comes online.", "text-warning");
            await Clients.Group($"device-terminal-{deviceId}").TerminalOutput(
                "[QUEUED] Device is currently offline. Command has been queued and will automatically execute as soon as the agent comes online.", "text-warning");
            return;
        }

        var authTokenForUploadingResults = _expiringTokenService.GetToken(
            Time.Now.AddMinutes(5),
            userResult.Value.OrganizationID,
            deviceId);
        var senderUsername = !string.IsNullOrWhiteSpace(userResult.Value.Email)
            ? userResult.Value.Email
            : (Context.User?.Identity?.Name ?? "ReactUI");

        await Groups.AddToGroupAsync(Context.ConnectionId, $"device-terminal-{deviceId}");

        await _agentHub.Clients.Client(connectionId).ExecuteCommand(
            shell,
            command,
            authTokenForUploadingResults,
            senderUsername,
            Context.ConnectionId,
            runAsSystem); // Agent sends results back to THIS ViewerHub ConnectionId via IMessenger
    }

    public async Task JoinTerminalSession(string deviceId)
    {
        using var tenantScope = BeginTenantScope(await ResolveTenantAsync());
        if (string.IsNullOrWhiteSpace(deviceId))
        {
            return;
        }

        if (!await CallerHasAccessToDeviceAsync(deviceId))
        {
            _logger.LogWarning("JoinTerminalSession rejected: unauthorized caller for device {deviceId}.", deviceId);
            await Clients.Client(Context.ConnectionId).TerminalOutput(
                "ERROR: Access denied. User does not have access to target device.", "text-danger");
            return;
        }

        await Groups.AddToGroupAsync(Context.ConnectionId, $"device-terminal-{deviceId}");
        _logger.LogInformation("Viewer connection {connId} joined terminal session group for device {deviceId}.", Context.ConnectionId, deviceId);
    }

    public async Task LeaveTerminalSession(string deviceId)
    {
        using var tenantScope = BeginTenantScope(await ResolveTenantAsync());
        if (string.IsNullOrWhiteSpace(deviceId))
        {
            return;
        }

        await Groups.RemoveFromGroupAsync(Context.ConnectionId, $"device-terminal-{deviceId}");
        _logger.LogInformation("Viewer connection {connId} left terminal session group for device {deviceId}.", Context.ConnectionId, deviceId);
    }

    private static readonly ConcurrentDictionary<string, ConcurrentDictionary<string, string>> ActiveTerminalSessions = new();

    public static bool IsAuthorizedTerminalViewer(string deviceId, string viewerConnectionId) =>
        !string.IsNullOrWhiteSpace(deviceId) &&
        !string.IsNullOrWhiteSpace(viewerConnectionId) &&
        ActiveTerminalSessions.TryGetValue(viewerConnectionId, out var sessions) &&
        sessions.Values.Any(d => string.Equals(d, deviceId, StringComparison.Ordinal));

    public async Task StartInteractiveTerminal(string deviceId, string shellMode)
    {
        using var tenantScope = BeginTenantScope(await ResolveTenantAsync());
        if (!await CallerHasAccessToDeviceAsync(deviceId))
        {
            _logger.LogWarning("StartInteractiveTerminal rejected: unauthorized caller for device {deviceId}.", deviceId);
            await Clients.Client(Context.ConnectionId).TerminalDataReceived(
                "ERROR: Access denied. You do not have access to target device.\r\n");
            return;
        }

        var userId = Context.UserIdentifier ?? Context.User?.FindFirst(System.Security.Claims.ClaimTypes.NameIdentifier)?.Value;
        if (!string.IsNullOrWhiteSpace(userId))
        {
            var userResult = await _dataService.GetUserById(userId);
            if (userResult.IsSuccess && userResult.Value != null && userResult.Value.IsL1Technician)
            {
                await Clients.Client(Context.ConnectionId).TerminalDataReceived( 
                    "ERROR: Execution denied. L1 Technicians are restricted from executing commands.\r\n");
                return;
            }
        }

        if (!await CallerHasPermissionAsync("remote-control:terminal"))
        {
            await Clients.Client(Context.ConnectionId).TerminalDataReceived(
                "ERROR: Permission denied. 'remote-control:terminal' permission is required.\r\n");
            return;
        }

        if (!_agentSessionCache.TryGetConnectionId(deviceId, out var connectionId))
        {
            await Clients.Client(Context.ConnectionId).TerminalDataReceived(
                "ERROR: Device is offline or agent not connected.\r\n");
            return;
        }

        var sessionId = Guid.NewGuid().ToString();
        ActiveTerminalSessions.GetOrAdd(Context.ConnectionId, _ => new())[sessionId] = deviceId;

        await Clients.Client(Context.ConnectionId).TerminalSessionStarted(sessionId);
        await _agentHub.Clients.Client(connectionId).StartInteractiveTerminal(sessionId, shellMode, Context.ConnectionId);
    }

    public async Task StopInteractiveTerminal(string deviceId, string sessionId)
    {
        using var tenantScope = BeginTenantScope(await ResolveTenantAsync());
        if (!await CallerHasAccessToDeviceAsync(deviceId)) return;

        if (ActiveTerminalSessions.TryGetValue(Context.ConnectionId, out var sessions))
        {
            sessions.TryRemove(sessionId, out _);
        }

        if (_agentSessionCache.TryGetConnectionId(deviceId, out var connectionId))
        {
            await _agentHub.Clients.Client(connectionId).StopInteractiveTerminal(sessionId);
        }
    }

    public async Task SendTerminalInput(string deviceId, string sessionId, string base64Data)
    {
        using var tenantScope = BeginTenantScope(await ResolveTenantAsync());
        if (!await CallerHasAccessToDeviceAsync(deviceId) || !await CallerHasPermissionAsync("remote-control:terminal"))
        {
            await Clients.Client(Context.ConnectionId).TerminalDataReceived("ERROR: Access denied.\r\n");
            return;
        }
        
        if (_agentSessionCache.TryGetConnectionId(deviceId, out var connectionId))
        {
            await _agentHub.Clients.Client(connectionId).SendTerminalInput(sessionId, base64Data);
        }
    }

    public async Task ResizeTerminal(string deviceId, string sessionId, int cols, int rows)
    {
        using var tenantScope = BeginTenantScope(await ResolveTenantAsync());
        if (!await CallerHasAccessToDeviceAsync(deviceId)) return;

        if (_agentSessionCache.TryGetConnectionId(deviceId, out var connectionId))
        {
            await _agentHub.Clients.Client(connectionId).ResizeTerminal(sessionId, cols, rows);
        }
    }

    // NOTE (FU4): GetDesktopStream is intentionally not tenant-scoped. It is
    // a streaming iterator over an in-memory stream cache (no EF queries),
    // and access was already gated by SendScreenCastRequestToDevice's
    // CallerHasAccessToDeviceAsync check when the session was joined.
    public async IAsyncEnumerable<byte[]> GetDesktopStream()
    {
        // The byte stream is produced on the owning instance only; if this
        // viewer landed on the wrong instance, redirect instead of waiting
        // for a stream that can never arrive here.
        if (!string.IsNullOrWhiteSpace(SessionInfo.StreamOwnerInstanceId) &&
            !string.Equals(SessionInfo.StreamOwnerInstanceId, _instanceInfo.InstanceId, StringComparison.Ordinal) &&
            !string.IsNullOrWhiteSpace(SessionInfo.StreamOwnerUrl))
        {
            await Clients.Caller.StreamRedirect(SessionInfo.StreamOwnerUrl);
            yield break;
        }

        var sessionResult = await _streamCache.WaitForStreamSession(
            SessionInfo.StreamId,
            Context.ConnectionId,
            TimeSpan.FromSeconds(30));

        if (!sessionResult.IsSuccess)
        {
            _logger.LogError("Timed out while waiting for desktop stream.");
            await Clients.Caller.ShowMessage("Request timed out");
            yield break;
        }

        var signaler = sessionResult.Value;

        if (signaler.Stream is null)
        {
            _logger.LogError("Stream was null.");
            yield break;
        }

        SessionInfo.StreamerState = StreamerState.Connected;

        try
        {
            await foreach (var chunk in signaler.Stream)
            {
                yield return chunk;
            }
        }
        finally
        {
            signaler.EndSignal.Release();
            _logger.LogInformation("Streaming session ended for {sessionId}.", SessionInfo.StreamId);
        }
    }

    public async Task SetCaptureEngine(string engine)
    {
        if (Context.User?.Identity?.IsAuthenticated != true ||
            !SessionInfo.ViewerList.Contains(Context.ConnectionId) ||
            string.IsNullOrWhiteSpace(SessionInfo.DesktopConnectionId))
        {
            return;
        }

        var normalized = (engine ?? "auto").Trim().ToLowerInvariant();
        if (normalized is not ("auto" or "screencapturekit" or "coregraphics"))
        {
            return;
        }

        await _desktopHub.Clients.Client(SessionInfo.DesktopConnectionId).SetCaptureEngine(normalized);
    }

    public async Task SetVideoCodec(string codec)
    {
        if (Context.User?.Identity?.IsAuthenticated != true ||
            !SessionInfo.ViewerList.Contains(Context.ConnectionId) ||
            string.IsNullOrWhiteSpace(SessionInfo.DesktopConnectionId))
        {
            return;
        }

        var normalized = (codec ?? "auto").Trim().ToLowerInvariant();
        if (normalized is not ("auto" or "h264" or "jpeg"))
        {
            return;
        }

        await _desktopHub.Clients.Client(SessionInfo.DesktopConnectionId).SetVideoCodec(normalized);
    }

    public async Task<RemoteControlViewerOptions> GetViewerOptions()
    {
        using var tenantScope = BeginTenantScope(await ResolveTenantAsync());
        if (Context.User?.Identity?.IsAuthenticated != true ||
            string.IsNullOrWhiteSpace(SessionInfo.DeviceId) ||
            !SessionInfo.ViewerList.Contains(Context.ConnectionId))
        {
            return new RemoteControlViewerOptions { ShouldRecordSession = false, Platform = "Windows" };
        }

        var settings = await _dataService.GetSettings();
        var platform = "Windows";
        if (!string.IsNullOrWhiteSpace(SessionInfo.DeviceId))
        {
            var deviceResult = await _dataService.GetDevice(SessionInfo.DeviceId);
            if (deviceResult.IsSuccess)
            {
                var dev = deviceResult.Value;
                var osDesc = dev.OSDescription ?? string.Empty;
                if (!string.IsNullOrWhiteSpace(dev.Platform) && !string.Equals(dev.Platform, "Unix", StringComparison.OrdinalIgnoreCase))
                {
                    platform = dev.Platform;
                }
                else if (osDesc.Contains("mac", StringComparison.OrdinalIgnoreCase) || osDesc.Contains("darwin", StringComparison.OrdinalIgnoreCase))
                {
                    platform = "macOS";
                }
                else if (osDesc.Contains("linux", StringComparison.OrdinalIgnoreCase) || osDesc.Contains("ubuntu", StringComparison.OrdinalIgnoreCase))
                {
                    platform = "Linux";
                }
            }
        }

        var shouldRecord = settings.EnableRemoteControlRecording;
        if (!string.IsNullOrWhiteSpace(SessionInfo.OrganizationId))
        {
            var orgConfig = await _dataService.GetOrganizationConfig(SessionInfo.OrganizationId);
            shouldRecord = orgConfig.EnableRemoteControlRecording;
        }

        return new RemoteControlViewerOptions()
        {
            ShouldRecordSession = shouldRecord,
            Platform = platform
        };
    }

    private static readonly HashSet<string> AllowedDiagnosticTools = new(StringComparer.OrdinalIgnoreCase)
    {
        "taskmgr", "eventvwr", "services", "perfmon", "resmon", "devmgmt", "cmd", "powershell"
    };

    public async Task<Result> LaunchDiagnosticTool(string toolName, bool asSystem = false)
    {
        using var tenantScope = BeginTenantScope(await ResolveTenantAsync());
        try
        {
            if (string.IsNullOrWhiteSpace(SessionInfo?.DeviceId) || !await CallerHasAccessToDeviceAsync(SessionInfo.DeviceId))
            {
                _logger.LogWarning("LaunchDiagnosticTool rejected: unauthorized caller for device {DeviceId}.", SessionInfo?.DeviceId);
                return Result.Fail("Access denied to target device.");
            }

            if (SessionInfo.ViewOnly)
            {
                return Result.Fail("Diagnostic tools are disabled in View-Only mode.");
            }

            if (string.IsNullOrWhiteSpace(toolName) || !AllowedDiagnosticTools.Contains(toolName.Trim()))
            {
                return Result.Fail("Unsupported diagnostic tool.");
            }

            if (asSystem || toolName.Equals("cmd", StringComparison.OrdinalIgnoreCase) || toolName.Equals("powershell", StringComparison.OrdinalIgnoreCase))
            {
                if (!await CallerHasPermissionAsync("scripts:run"))
                {
                    return Result.Fail("Permission 'scripts:run' is required to launch elevated or shell tools.");
                }
            }
            else if (!await CallerHasPermissionAsync("remote-control:connect"))
            {
                return Result.Fail("Permission 'remote-control:connect' is required.");
            }

            bool dispatched = false;

            // 1. Dispatch directly to desktop screen caster (running in user's active GUI desktop session)
            // This is the active screen the technician is viewing and controlling.
            if (!string.IsNullOrWhiteSpace(SessionInfo.DesktopConnectionId))
            {
                try
                {
                    await _desktopHub.Clients.Client(SessionInfo.DesktopConnectionId).LaunchDiagnosticTool(toolName, asSystem);
                    dispatched = true;
                    _logger.LogInformation("Dispatched diagnostic tool {Tool} (AsSystem: {AsSystem}) to desktop client {DesktopId}", toolName, asSystem, SessionInfo.DesktopConnectionId);
                }
                catch (Exception ex)
                {
                    _logger.LogWarning(ex, "Could not dispatch diagnostic tool to desktop client {Id}", SessionInfo.DesktopConnectionId);
                }
            }

            // 2. Fallback to background agent service if desktop connection is not active or failed
            if (!dispatched)
            {
                var agentConnId = SessionInfo.AgentConnectionId;
                if (string.IsNullOrWhiteSpace(agentConnId) || !_agentSessionCache.TryGetConnectionId(SessionInfo.DeviceId, out _))
                {
                    if (!string.IsNullOrWhiteSpace(SessionInfo.DeviceId) &&
                        _agentSessionCache.TryGetConnectionId(SessionInfo.DeviceId, out var resolvedId))
                    {
                        agentConnId = resolvedId;
                        SessionInfo.AgentConnectionId = resolvedId;
                    }
                }

                if (!string.IsNullOrWhiteSpace(agentConnId))
                {
                    try
                    {
                        await _agentHub.Clients.Client(agentConnId).LaunchInteractiveTool(toolName, asSystem);
                        dispatched = true;
                        _logger.LogInformation("Dispatched diagnostic tool {Tool} to agent {AgentId}", toolName, agentConnId);
                    }
                    catch (Exception ex)
                    {
                        _logger.LogWarning(ex, "Could not dispatch diagnostic tool to agent {Id}", agentConnId);
                    }
                }
            }

            if (!dispatched)
            {
                return Result.Fail("Neither desktop session nor agent service is available to launch the tool.");
            }

            return Result.Ok();
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Error while launching interactive tool {toolName}.", toolName);
            return Result.Fail(ex);
        }
    }

    public async Task<Result> RebootDevice()
    {
        using var tenantScope = BeginTenantScope(await ResolveTenantAsync());
        try
        {
            if (string.IsNullOrWhiteSpace(SessionInfo?.DeviceId) || !await CallerHasAccessToDeviceAsync(SessionInfo.DeviceId))
            {
                _logger.LogWarning("RebootDevice rejected: unauthorized caller for device {DeviceId}.", SessionInfo?.DeviceId);
                return Result.Fail("Access denied to target device.");
            }

            if (!await CallerHasPermissionAsync("inventory:edit"))
            {
                return Result.Fail("Permission 'inventory:edit' is required to reboot devices.");
            }

            var agentConnId = SessionInfo.AgentConnectionId;
            if (string.IsNullOrWhiteSpace(agentConnId) || !_agentSessionCache.TryGetConnectionId(SessionInfo.DeviceId, out _))
            {
                if (!string.IsNullOrWhiteSpace(SessionInfo.DeviceId) &&
                    _agentSessionCache.TryGetConnectionId(SessionInfo.DeviceId, out var resolvedId))
                {
                    agentConnId = resolvedId;
                    SessionInfo.AgentConnectionId = resolvedId;
                }
            }

            if (string.IsNullOrWhiteSpace(agentConnId))
            {
                return Result.Fail("Agent connection ID is missing.");
            }

            _logger.LogInformation("Reboot requested for device {deviceId} in session {sessionId} by {username}.",
                SessionInfo.DeviceId,
                SessionInfo.UnattendedSessionId,
                Context.User?.Identity?.Name ?? "Technician");

            await _agentHub.Clients.Client(agentConnId).RebootDevice();
            return Result.Ok();
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Error while rebooting device.");
            return Result.Fail(ex);
        }
    }

    public async Task InvokeCtrlAltDel()
    {
        using var tenantScope = BeginTenantScope(await ResolveTenantAsync());
        try
        {
            if (string.IsNullOrWhiteSpace(SessionInfo?.DeviceId) || !await CallerHasAccessToDeviceAsync(SessionInfo.DeviceId))
            {
                _logger.LogWarning("InvokeCtrlAltDel rejected: unauthorized caller for device {DeviceId}.", SessionInfo?.DeviceId);
                return;
            }

            var agentConnId = SessionInfo.AgentConnectionId;
            if (string.IsNullOrWhiteSpace(agentConnId) || !_agentSessionCache.TryGetConnectionId(SessionInfo.DeviceId, out _))
            {
                if (!string.IsNullOrWhiteSpace(SessionInfo.DeviceId) &&
                    _agentSessionCache.TryGetConnectionId(SessionInfo.DeviceId, out var resolvedId))
                {
                    agentConnId = resolvedId;
                    SessionInfo.AgentConnectionId = resolvedId;
                }
            }

            if (!string.IsNullOrWhiteSpace(agentConnId))
            {
                await _agentHub.Clients.Client(agentConnId).InvokeCtrlAltDel();
            }
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Error while invoking Ctrl+Alt+Del.");
        }
    }

    public override async Task OnConnectedAsync()
    {
        if (!await IsOriginAllowedAsync())
        {
            _logger.LogWarning("Rejecting ViewerHub connection {ConnectionId} with untrusted Origin.", Context.ConnectionId);
            Context.Abort();
            return;
        }

        // FU4 fail-closed parity with TenantContextMiddleware: an
        // authenticated user who cannot be resolved to an organization is
        // aborted at connect time. The resolved tenant is cached in
        // Context.Items and re-applied per invocation (see ResolveTenantAsync).
        // DesktopHub/AgentHub intentionally stay unscoped: they are
        // device-token authenticated (no user) and enforce per-device org
        // checks (DeviceTokenValidation / CallerHasAccessToDeviceAsync).
        if (Context.User?.Identity?.IsAuthenticated == true)
        {
            var resolution = await ResolveTenantAsync();
            if (resolution is { Kind: TenantResolutionKind.Unresolvable })
            {
                return;
            }
        }

        await base.OnConnectedAsync();
    }

    private async Task<bool> IsOriginAllowedAsync()
    {
        var httpContext = Context.GetHttpContext();
        if (httpContext is null)
        {
            return true;
        }

        var origin = httpContext.Request.Headers.Origin.FirstOrDefault();
        if (string.IsNullOrWhiteSpace(origin))
        {
            return true;
        }

        if (!Uri.TryCreate(origin, UriKind.Absolute, out var originUri))
        {
            return false;
        }

        var host = httpContext.Request.Host.Host;
        if (!string.IsNullOrEmpty(host) &&
            string.Equals(originUri.Host, host, StringComparison.OrdinalIgnoreCase))
        {
            return true;
        }

        try
        {
            var settings = await _dataService.GetSettings();
            foreach (var trusted in settings.TrustedCorsOrigins ?? [])
            {
                if (string.IsNullOrWhiteSpace(trusted))
                {
                    continue;
                }

                if (string.Equals(origin.TrimEnd('/'), trusted.TrimEnd('/'), StringComparison.OrdinalIgnoreCase))
                {
                    return true;
                }

                if (Uri.TryCreate(trusted, UriKind.Absolute, out var trustedUri) &&
                    string.Equals(originUri.Host, trustedUri.Host, StringComparison.OrdinalIgnoreCase) &&
                    originUri.Port == trustedUri.Port)
                {
                    return true;
                }
            }
        }
        catch (Exception ex)
        {
            _logger.LogDebug(ex, "Failed to load trusted origins for ViewerHub Origin check; falling back to same-origin only.");
        }

        return false;
    }

    public override async Task OnDisconnectedAsync(Exception? exception)
    {
        if (!string.IsNullOrWhiteSpace(SessionInfo.DesktopConnectionId))
        {
            await _desktopHub.Clients
                .Client(SessionInfo.DesktopConnectionId)
                .ViewerDisconnected(Context.ConnectionId);
        }

        if (ActiveTerminalSessions.TryRemove(Context.ConnectionId, out var sessions))
        {
            foreach (var kvp in sessions)
            {
                var sessionId = kvp.Key;
                var deviceId = kvp.Value;
                if (_agentSessionCache.TryGetConnectionId(deviceId, out var connectionId))
                {
                    try
                    {
                        await _agentHub.Clients.Client(connectionId).StopInteractiveTerminal(sessionId);
                    }
                    catch (Exception ex)
                    {
                        _logger.LogWarning(ex, "Failed to send StopInteractiveTerminal to agent for device {deviceId} on viewer disconnect.", deviceId);
                    }
                }
            }
        }

        AgentHub.RevokeChatViewer(Context.ConnectionId);
        SessionInfo.RemoveViewer(Context.ConnectionId);
        await base.OnDisconnectedAsync(exception);
    }

    public Task SendDtoToClient(byte[] dtoWrapper)
    {
        // No EF queries on this path (pure relay to the desktop hub), so no
        // tenant scope is needed; see GetDesktopStream note.
        if (string.IsNullOrWhiteSpace(SessionInfo.DesktopConnectionId) || SessionInfo.ViewOnly)
        {
            return Task.CompletedTask;
        }

        return _desktopHub.Clients
            .Client(SessionInfo.DesktopConnectionId)
            .SendDtoToClient(dtoWrapper, Context.ConnectionId);
    }
    public async Task<Result> SendScreenCastRequestToDevice(string sessionId, string accessKey, string requesterName)
    {
        using var tenantScope = BeginTenantScope(await ResolveTenantAsync());
        if (_instanceInfo.IsDraining)
        {
            return Result.Fail("Server instance is restarting; please reconnect.");
        }

        if (string.IsNullOrWhiteSpace(sessionId))
        {
            return Result.Fail("Session ID cannot be empty.");
        }

        if (!_desktopSessionCache.TryGetValue(sessionId, out var session))
        {
            return Result.Fail("Session ID not found.");
        }

        if (string.IsNullOrWhiteSpace(accessKey) || 
            string.IsNullOrWhiteSpace(session.AccessKey) || 
            !System.Security.Cryptography.CryptographicOperations.FixedTimeEquals(
                System.Text.Encoding.UTF8.GetBytes(session.AccessKey), 
                System.Text.Encoding.UTF8.GetBytes(accessKey)))
        {
            _logger.LogError("Access key does not match for remote session. " +
                "Session ID: {sessionId}. Requester Name: {requesterName}. Connection ID: {connectionId}",
                sessionId, requesterName, Context.ConnectionId);
            return Result.Fail("Authorization failed.");
        }

        if (Context.User?.Identity?.IsAuthenticated != true)
        {
            _logger.LogWarning("Remote session {sessionId} requires authentication, but caller is unauthenticated.", sessionId);
            return Result.Fail("Authentication is required to view this session.");
        }

        if (!await CallerHasAccessToDeviceAsync(session.DeviceId))
        {
            _logger.LogWarning("Access denied to target device {DeviceId} in session {SessionId} for caller {User}.",
                session.DeviceId, sessionId, Context.User?.Identity?.Name);
            return Result.Fail("Access denied to target device.");
        }

        SessionInfo = session;
        SessionInfo.AddViewer(Context.ConnectionId);
        SessionInfo.StreamId = Guid.NewGuid();
        RequesterDisplayName = requesterName;

        if (Context.User?.Identity?.IsAuthenticated == true)
        {
            SessionInfo.RequesterUserName = Context.User.Identity.Name ?? string.Empty;
        }

        var logMessage = $"Remote control session requested.  " +
                            $"Login ID (if logged in): {Context.User?.Identity?.Name}.  " +
                            $"Machine Name: {SessionInfo.MachineName}.  " +
                            $"Stream ID: {SessionInfo.StreamId}.  " +
                            $"Requester Name (if specified): {RequesterDisplayName}.  " +
                            $"Connection ID: {Context.ConnectionId}. User ID: {Context.UserIdentifier}.  " +
                            $"Screen Caster Connection ID: {SessionInfo.DesktopConnectionId}.  " +
                            $"Mode: {SessionInfo.Mode}.  " +
                            $"Requester IP Address: {Context.GetHttpContext()?.Connection?.RemoteIpAddress}";

        _logger.LogInformation("{msg}", logMessage);

        // Media relay assignment: pick the lowest-latency relay from the
        // viewer's measurements plus live load. When a relay is assigned,
        // the desktop streams to it directly and the viewer is told where
        // to connect; otherwise the legacy server-streaming path is used.
        string? relayUrl = null;
        string? viewerRelayToken = null;
        if (_relayTokens.IsEnabled)
        {
            var bestRelay = _relaySelection.SelectBest(SessionInfo.ViewerRelayRtts);
            if (bestRelay is not null)
            {
                relayUrl = bestRelay.Url;
                SessionInfo.RelayId = bestRelay.Id;
                SessionInfo.RelayUrl = bestRelay.Url;
                SessionInfo.NotifyChanged();

                var desktopToken = _relayTokens.Mint(sessionId, "desktop", TimeSpan.FromMinutes(5));
                viewerRelayToken = _relayTokens.Mint(sessionId, "viewer", TimeSpan.FromMinutes(5));
                await _desktopHub.Clients
                    .Client(SessionInfo.DesktopConnectionId)
                    .RelayAssigned(bestRelay.Url, desktopToken);
            }
        }

        if (SessionInfo.Mode == RemoteControlMode.Unattended)
        {
            if (SessionInfo.RequireConsent)
            {
                var request = new RemoteControlAccessRequest(
                    Context.ConnectionId,
                    RequesterDisplayName,
                    SessionInfo.OrganizationName);

                var result = await _desktopHub.Clients
                    .Client(SessionInfo.DesktopConnectionId)
                    .PromptForAccess(request);

                if (result != Shared.Enums.PromptForAccessResult.Accepted)
                {
                    return Result.Fail($"Access request failed.  Reason: {result}");
                }
            }

            SessionInfo.RequireConsent = false;

            await _desktopHub.Clients
                .Client(SessionInfo.DesktopConnectionId)
                .GetScreenCast(
                    Context.ConnectionId,
                    RequesterDisplayName,
                    SessionInfo.NotifyUserOnStart,
                    SessionInfo.StreamId);
        }
        else
        {
            SessionInfo.Mode = RemoteControlMode.Attended;
            await _desktopHub.Clients
                .Client(SessionInfo.DesktopConnectionId)
                .RequestScreenCast(
                    Context.ConnectionId,
                    RequesterDisplayName,
                    SessionInfo.NotifyUserOnStart,
                    SessionInfo.StreamId);
        }

        return new Result(true)
        {
            RelayUrl = relayUrl,
            RelayToken = viewerRelayToken,
            MediaPublicKeyPem = SessionInfo.DesktopPublicKeyPem
        };
    }

    public async Task StoreSessionRecording(IAsyncEnumerable<byte[]> webmStream)
    {
        using var tenantScope = BeginTenantScope(await ResolveTenantAsync());
        if (Context.User?.Identity?.IsAuthenticated != true ||
            string.IsNullOrWhiteSpace(SessionInfo.DeviceId) ||
            !SessionInfo.ViewerList.Contains(Context.ConnectionId) ||
            !await CallerHasAccessToDeviceAsync(SessionInfo.DeviceId))
        {
            _logger.LogWarning("Rejected unauthorized StoreSessionRecording attempt on connection {ConnectionId}.", Context.ConnectionId);
            return;
        }

        try
        {
            await _sessionRecordingSink.SinkWebmStream(webmStream, SessionInfo);
        }
        catch (OperationCanceledException)
        {
            _logger.LogInformation("Session recording stopped for stream {streamId}.", SessionInfo.StreamId);
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Error while storing session recording for stream {streamId}.", SessionInfo.StreamId);
        }
    }

    public async Task SendChat(string deviceId, string message, bool disconnected)
    {
        using var tenantScope = BeginTenantScope(await ResolveTenantAsync());
        var userId = Context.User?.FindFirst(System.Security.Claims.ClaimTypes.NameIdentifier)?.Value;
        if (string.IsNullOrWhiteSpace(userId) || !_dataService.DoesUserHaveAccessToDevice(deviceId, userId))
        {
            _logger.LogWarning("Chat rejected: unauthorized user or device not found. Device ID: {deviceId}.", deviceId);
            return;
        }

        if (!_agentSessionCache.TryGetConnectionId(deviceId, out var connectionId) ||
            !_agentSessionCache.TryGetByDeviceId(deviceId, out var device))
        {
            _logger.LogWarning("Chat rejected: device is not online. Device ID: {deviceId}.", deviceId);
            return;
        }

        var orgResult = await _dataService.GetOrganizationNameByUserName(Context.User?.Identity?.Name ?? string.Empty);
        var orgName = orgResult.IsSuccess ? orgResult.Value : string.Empty;
        var senderName = Context.User?.Identity?.Name ?? "Technician";

        if (disconnected)
        {
            AgentHub.RevokeChatViewer(deviceId, Context.ConnectionId);
        }
        else
        {
            AgentHub.AuthorizeChatViewer(deviceId, Context.ConnectionId);
        }

        await _agentHub.Clients.Client(connectionId).SendChatMessage(
            senderName,
            message,
            orgName,
            device.OrganizationID,
            disconnected,
            Context.ConnectionId);
    }

    public async Task<Result> WakeDevice(string deviceId)
    {
        using var tenantScope = BeginTenantScope(await ResolveTenantAsync());
        try
        {
            var userId = Context.User?.FindFirst(System.Security.Claims.ClaimTypes.NameIdentifier)?.Value;
            if (string.IsNullOrWhiteSpace(userId) || !_dataService.DoesUserHaveAccessToDevice(deviceId, userId))
            {
                return Result.Fail("Unauthorized.");
            }

            var deviceResult = await _dataService.GetDevice(deviceId);
            if (!deviceResult.IsSuccess)
            {
                return Result.Fail("Device not found.");
            }
            var deviceToWake = deviceResult.Value;

            var userResult = await _dataService.GetUserById(userId);
            if (!userResult.IsSuccess)
            {
                return Result.Fail("User not found.");
            }
            var user = userResult.Value;

            var availableDevices = _agentSessionCache
                .GetAllDevices()
                .Where(x =>
                     x.OrganizationID == user.OrganizationID &&
                    (x.DeviceGroupID == deviceToWake.DeviceGroupID || x.PublicIP == deviceToWake.PublicIP))
                .ToArray();

            foreach (var peerDevice in availableDevices)
            {
                foreach (var mac in deviceToWake.MacAddresses ?? Array.Empty<string>())
                {
                    if (_agentSessionCache.TryGetConnectionId(peerDevice.ID, out var connectionId))
                    {
                        _logger.LogInformation(
                            "Sending wake command for device {deviceName} ({deviceId}) to " +
                            "peer device {peerDeviceName} ({peerDeviceId}).  " +
                            "Sender: {username}.",
                            deviceToWake.DeviceName,
                            deviceToWake.ID,
                            peerDevice.DeviceName,
                            peerDevice.ID,
                            user.UserName);
                        await _agentHub.Clients.Client(connectionId).WakeDevice(mac);
                    }
                }
            }

            return Result.Ok();
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Error waking device {deviceId}.", deviceId);
            return Result.Fail(ex);
        }
    }

    public async Task<bool> TransferFileFromBrowserToAgent(string deviceId, string transferId, string[] fileIds, string targetDirectory = "")
    {
        using var tenantScope = BeginTenantScope(await ResolveTenantAsync());
        var userId = Context.User?.FindFirst(System.Security.Claims.ClaimTypes.NameIdentifier)?.Value;
        if (string.IsNullOrWhiteSpace(userId))
        {
            userId = Context.User?.Identity?.Name;
        }

        var hasAccess = !string.IsNullOrWhiteSpace(userId) && _dataService.DoesUserHaveAccessToDevice(deviceId, userId);
        if (!hasAccess && Context.User?.Identity?.Name != null)
        {
            var userResult = await _dataService.GetUserByName(Context.User.Identity.Name);
            if (userResult.IsSuccess)
            {
                hasAccess = _dataService.DoesUserHaveAccessToDevice(deviceId, userResult.Value);
            }
        }

        if (!hasAccess || !await CallerHasPermissionAsync("remote-control:file-transfer"))
        {
            _logger.LogWarning("File transfer rejected: unauthorized user or missing permission. Device ID: {deviceId}.", deviceId);
            return false;
        }

        if (!_agentSessionCache.TryGetConnectionId(deviceId, out var connectionId))
        {
            _logger.LogWarning("File transfer rejected: device is not online. Device ID: {deviceId}.", deviceId);
            return false;
        }

        var devOrgId = _agentSessionCache.TryGetByDeviceId(deviceId, out var onlineDev) ? onlineDev.OrganizationID : null;
        var authToken = _expiringTokenService.GetToken(Time.Now.AddMinutes(5), devOrgId, deviceId);

        await _agentHub.Clients
            .Client(connectionId)
            .TransferFileFromBrowserToAgent(
                transferId,
                fileIds,
                Context.ConnectionId,
                authToken,
                targetDirectory);

        return true;
    }

    public async Task UninstallAgents(string[] deviceIds)
    {
        using var tenantScope = BeginTenantScope(await ResolveTenantAsync());
        var userId = Context.User?.FindFirst(System.Security.Claims.ClaimTypes.NameIdentifier)?.Value;
        if (string.IsNullOrWhiteSpace(userId) || !await CallerHasPermissionAsync("inventory:uninstall-agent"))
        {
            _logger.LogWarning("Uninstall agents request rejected: unauthorized user or missing inventory:uninstall-agent permission.");
            return;
        }

        var allowedDeviceIds = deviceIds.Where(id => _dataService.DoesUserHaveAccessToDevice(id, userId)).ToArray();
        if (allowedDeviceIds.Length == 0)
        {
            return;
        }

        foreach (var id in allowedDeviceIds)
        {
            if (_agentSessionCache.TryGetConnectionId(id, out var connectionId))
            {
                await _agentHub.Clients.Client(connectionId).UninstallAgent();
            }
        }

        _dataService.RemoveDevices(allowedDeviceIds);
    }
}


