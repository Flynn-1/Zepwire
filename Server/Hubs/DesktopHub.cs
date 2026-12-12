using System.Collections.Concurrent;
using System.Security.Cryptography;
using System.Text;
using Zepwire.Server.Enums;
using Zepwire.Server.Models;
using Zepwire.Server.Services;
using Zepwire.Shared.Enums;
using Zepwire.Shared.Interfaces;
using Zepwire.Server.Auth;
using Zepwire.Server.Data;
using Zepwire.Shared;
using Microsoft.AspNetCore.SignalR;

namespace Zepwire.Server.Hubs;

public class DesktopHub : Hub<IDesktopHubClient>
{
    private readonly IAgentHubSessionCache _agentCache;
    private readonly ILogger<DesktopHub> _logger;
    private readonly IRemoteControlSessionCache _sessionCache;
    private readonly IDesktopStreamCache _streamCache;
    private readonly IHubContext<ViewerHub, IViewerHubClient> _viewerHub;
    private readonly IHubContext<AgentHub, IAgentHubClient> _agentHub;
    private readonly IAppDbFactory _appDbFactory;
    private readonly IServerInstanceInfo _instanceInfo;

    private static readonly ConcurrentDictionary<string, Queue<DateTimeOffset>> _sessionIdRequestsByIp = new();
    private static readonly TimeSpan _sessionIdRateWindow = TimeSpan.FromMinutes(1);
    private const int MaxSessionIdRequestsPerIpPerWindow = 10;

    public DesktopHub(
        IRemoteControlSessionCache sessionCache,
        IDesktopStreamCache streamCache,
        IAgentHubSessionCache agentCache,
        IHubContext<AgentHub, IAgentHubClient> agentHub,
        IHubContext<ViewerHub, IViewerHubClient> viewerHub,
        IAppDbFactory appDbFactory,
        IServerInstanceInfo instanceInfo,
        ILogger<DesktopHub> logger)
    {
        _sessionCache = sessionCache;
        _agentCache = agentCache;
        _streamCache = streamCache;
        _viewerHub = viewerHub;
        _agentHub = agentHub;
        _appDbFactory = appDbFactory;
        _instanceInfo = instanceInfo;
        _logger = logger;
    }

    // The desktop stream produced on this connection can only be consumed
    // on this instance, so stamp this instance as the stream owner. Viewers
    // landing on another instance are redirected here (see ViewerHub).
    private void StampStreamOwner(RemoteControlSession session)
    {
        session.StreamOwnerInstanceId = _instanceInfo.InstanceId;
        session.StreamOwnerUrl = _instanceInfo.AdvertisedUrl;
        session.NotifyChanged();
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

    private HashSet<string> ViewerList => SessionInfo.ViewerList;

    private bool IsOriginAllowed()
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
        return !string.IsNullOrEmpty(host) &&
               string.Equals(originUri.Host, host, StringComparison.OrdinalIgnoreCase);
    }

    public async Task DisconnectViewer(string viewerID, bool notifyViewer)
    {
        if (!SessionInfo.ContainsViewer(viewerID))
        {
            return;
        }

        SessionInfo.RemoveViewer(viewerID);

        if (notifyViewer)
        {
            await _viewerHub.Clients.Client(viewerID).ViewerRemoved();
        }
    }

    public async Task<string> GetSessionID()
    {
        using var scope = _logger.BeginScope(nameof(GetSessionID));

        if (_instanceInfo.IsDraining)
        {
            throw new HubException("Server instance is restarting; please reconnect.");
        }

        if (SessionInfo.Mode == RemoteControlMode.Unattended)
        {
            _logger.LogWarning(
                "Rejected GetSessionID on unattended DesktopHub connection {ConnectionId}.",
                Context.ConnectionId);
            Context.Abort();
            throw new HubException("Cannot request attended session ID on an unattended connection.");
        }

        // Enforce max 1 active session ID per DesktopHub connection.
        if (!string.IsNullOrWhiteSpace(SessionInfo.AttendedSessionId) &&
            _sessionCache.TryGetValue(SessionInfo.AttendedSessionId, out _))
        {
            SessionInfo.SetSessionReadyState(true);
            return SessionInfo.AttendedSessionId;
        }

        var remoteIp = Context.GetHttpContext()?.Connection.RemoteIpAddress?.ToString() ?? "unknown";
        if (!TryConsumeSessionIdRateLimit(remoteIp))
        {
            _logger.LogWarning(
                "Rate limit exceeded for GetSessionID from IP {RemoteIp} on connection {ConnectionId}.",
                remoteIp,
                Context.ConnectionId);
            throw new HubException("Rate limit exceeded. Please try again later.");
        }

        SessionInfo.Mode = RemoteControlMode.Attended;

        var sessionId = string.Empty;
        var allocated = false;

        for (var attempt = 0; attempt < 10; attempt++)
        {
            // Cryptographically secure, unbiased 9-digit session code (100,000,000 - 999,999,999)
            var num = RandomNumberGenerator.GetInt32(100_000_000, 1_000_000_000);
            sessionId = num.ToString();

            SessionInfo.AttendedSessionId = sessionId;
            if (_sessionCache.TryAdd(sessionId, SessionInfo))
            {
                StampStreamOwner(SessionInfo);
                allocated = true;
                break;
            }
            await Task.Yield();
        }

        if (!allocated)
        {
            SessionInfo.AttendedSessionId = string.Empty;
            throw new HubException("Unable to allocate session ID.");
        }

        SessionInfo.SetSessionReadyState(true);
        return sessionId;
    }

    private static bool TryConsumeSessionIdRateLimit(string remoteIp)
    {
        var now = DateTimeOffset.UtcNow;
        var cutoff = now - _sessionIdRateWindow;
        var queue = _sessionIdRequestsByIp.GetOrAdd(remoteIp, _ => new Queue<DateTimeOffset>());

        bool allowed;
        lock (queue)
        {
            while (queue.Count > 0 && queue.Peek() < cutoff)
            {
                queue.Dequeue();
            }

            if (queue.Count >= MaxSessionIdRequestsPerIpPerWindow)
            {
                allowed = false;
            }
            else
            {
                queue.Enqueue(now);
                allowed = true;
            }
        }

        if (_sessionIdRequestsByIp.Count > 1024)
        {
            foreach (var kvp in _sessionIdRequestsByIp)
            {
                lock (kvp.Value)
                {
                    while (kvp.Value.Count > 0 && kvp.Value.Peek() < cutoff)
                    {
                        kvp.Value.Dequeue();
                    }

                    if (kvp.Value.Count == 0)
                    {
                        _sessionIdRequestsByIp.TryRemove(kvp.Key, out _);
                    }
                }
            }
        }

        return allowed;
    }

    /// <summary>
    /// Registers this desktop's RSA public key (PEM) so the viewer can wrap
    /// the media encryption key for end-to-end encrypted streaming.
    /// </summary>
    public void RegisterDesktopPublicKey(string publicKeyPem)
    {
        if (string.IsNullOrWhiteSpace(publicKeyPem))
        {
            return;
        }

        SessionInfo.DesktopPublicKeyPem = publicKeyPem;
        SessionInfo.NotifyChanged();
    }

    public Task NotifyRequesterUnattendedReady()
    {
        using var scope = _logger.BeginScope(nameof(NotifyRequesterUnattendedReady));

        if (!_sessionCache.TryGetValue($"{SessionInfo.UnattendedSessionId}", out var session))
        {
            _logger.LogError("Connection not found in cache.");
            return Task.CompletedTask;
        }

        StampStreamOwner(session);
        session.SetSessionReadyState(true);
        return Task.CompletedTask;
    }

    public async Task NotifySessionChanged(SessionSwitchReasonEx reason, int currentSessionId)
    {
        SessionInfo.StreamerState = StreamerState.ChangingSessions | StreamerState.DisconnectExpected;
        await _viewerHub.Clients.Clients(ViewerList).ShowMessage("Changing sessions");
        await NotifySessionChangedImpl(reason, currentSessionId);
    }

    public async Task NotifySessionEnding(SessionEndReasonsEx reason)
    {
        switch (reason)
        {
            case SessionEndReasonsEx.Logoff:
                SessionInfo.StreamerState = StreamerState.WindowsLoggingOff | StreamerState.DisconnectExpected;
                await _viewerHub.Clients.Clients(ViewerList).ShowMessage("Windows session ending");
                await NotifySessionChangedImpl(SessionSwitchReasonEx.SessionLogoff, -1);
                break;
            case SessionEndReasonsEx.SystemShutdown:
                SessionInfo.StreamerState = StreamerState.WindowsShuttingDown | StreamerState.DisconnectExpected;
                await _viewerHub.Clients.Clients(ViewerList).ShowMessage("Waiting for device to restart");
                break;
            default:
                break;
        }
    }

    public Task NotifyViewersRelaunchedScreenCasterReady(string[] viewerIDs)
    {
        var validViewerIds = viewerIDs.Where(id => ViewerList.Contains(id)).ToArray();
        if (validViewerIds.Length == 0)
        {
            return Task.CompletedTask;
        }

        SessionInfo.DesktopConnectionId = Context.ConnectionId;
        return _viewerHub.Clients
            .Clients(validViewerIds)
            .RelaunchedScreenCasterReady(
                SessionInfo.UnattendedSessionId,
                SessionInfo.AccessKey);
    }

    // FU4: DesktopHub is device-token authenticated (no user identity), so
    // no tenant scope is applied here. Tenancy is enforced per-device by
    // DeviceTokenValidation.IsValidDeviceTokenAsync below (org-scoped token
    // check) and by ViewerHub's CallerHasAccessToDeviceAsync on the viewer side.
    public override async Task OnConnectedAsync()
    {
        if (!IsOriginAllowed())
        {
            _logger.LogWarning("Rejecting DesktopHub connection {ConnectionId} with untrusted Origin.", Context.ConnectionId);
            Context.Abort();
            return;
        }

        // F-08: DesktopHub previously accepted any unauthenticated connection.
        // The desktop component runs alongside the agent on the endpoint, so it
        // authenticates with the same device verification token (passed by the
        // agent at launch as --device-token). Reject anything else.
        var httpContext = Context.GetHttpContext();
        string? orgId = null;
        if (httpContext is not null)
        {
            httpContext.Request.Headers.TryGetValue("X-OrganizationId", out var orgHeader);
            orgId = orgHeader.FirstOrDefault();
        }

        using var db = _appDbFactory.GetContext();
        var isValid = httpContext is not null &&
                      await DeviceTokenValidation.IsValidDeviceTokenAsync(db, httpContext.Request, orgId);

        if (!isValid)
        {
            _logger.LogWarning(
                "Rejecting unauthenticated DesktopHub connection {ConnectionId} from {RemoteIp}.",
                Context.ConnectionId,
                httpContext?.Connection.RemoteIpAddress);
            Context.Abort();
            return;
        }

        await base.OnConnectedAsync();
    }

    public override async Task OnDisconnectedAsync(Exception? exception)
    {
        _logger.LogDebug("Desktop app disconnected. Streamer State: {state}.  Viewer Count: {count}",
            SessionInfo.StreamerState,
            ViewerList.Count);

        SessionInfo.SetSessionReadyState(false);

        if (SessionInfo.Mode == RemoteControlMode.Attended)
        {
            SessionInfo.StreamerState = StreamerState.Disconnected;
            _ = _sessionCache.TryRemove(SessionInfo.AttendedSessionId, out _);
            await _viewerHub.Clients.Clients(ViewerList).ScreenCasterDisconnected();
        }
        else if (
            SessionInfo.Mode == RemoteControlMode.Unattended &&
            !SessionInfo.StreamerState.HasFlag(StreamerState.DisconnectExpected))
        {
            // Don't restart if consent wasn't granted on the first request.
            if (ViewerList.Count > 0 && SessionInfo.RequireConsent)
            {
                await RestartScreenCaster();
            }
            else
            {
                _ = _sessionCache.TryRemove($"{SessionInfo.UnattendedSessionId}", out _);
            }
        }

        await base.OnDisconnectedAsync(exception);
    }

    public async Task<Result<string>> PingViewer(string viewerConnectionId)
    {
        if (!ViewerList.Contains(viewerConnectionId))
        {
            return Result.Fail<string>("Viewer is not attached to this session.");
        }

        try
        {
            using var cts = new CancellationTokenSource(TimeSpan.FromSeconds(5));
            var response = await _viewerHub.Clients.Client(viewerConnectionId).PingViewer(cts.Token);
            return Result.Ok(response);
        }
        catch (Exception ex)
        {
            _logger.LogWarning(ex, "Failed to ping viewer with connection ID {connectionId}.", viewerConnectionId);
            return Result.Fail<string>("Failed to ping viewer.");
        }
    }

    public Task ReceiveAttendedSessionInfo(string machineName)
    {
        SessionInfo.DesktopConnectionId = Context.ConnectionId;
        SessionInfo.StartTime = DateTimeOffset.Now;
        SessionInfo.MachineName = machineName;

        return Task.CompletedTask;
    }

    public Task<Result> ReceiveUnattendedSessionInfo(Guid unattendedSessionId, string accessKey, string machineName, string requesterName, string organizationName)
    {
        if (unattendedSessionId == Guid.Empty)
        {
            _logger.LogWarning(
                "Rejected unattended session registration with empty session ID from connection {ConnectionId}.",
                Context.ConnectionId);
            Context.Abort();
            return Task.FromResult(Result.Fail("Invalid session ID."));
        }

        if (string.IsNullOrWhiteSpace(accessKey))
        {
            return Task.FromResult(Result.Fail("Access key is required."));
        }

        if (!_sessionCache.TryGetValue($"{unattendedSessionId}", out var existingSession))
        {
            _logger.LogWarning(
                "Rejected unattended session registration for unknown session ID {SessionId} from connection {ConnectionId}.",
                unattendedSessionId,
                Context.ConnectionId);
            Context.Abort();
            return Task.FromResult(Result.Fail("Session was not initiated on the server."));
        }

        if (existingSession.Mode == RemoteControlMode.Attended || existingSession.UnattendedSessionId != unattendedSessionId)
        {
            _logger.LogWarning(
                "Rejected unattended session registration for mismatched session ID {SessionId} from connection {ConnectionId}.",
                unattendedSessionId,
                Context.ConnectionId);
            Context.Abort();
            return Task.FromResult(Result.Fail("Invalid unattended session."));
        }

        if (string.IsNullOrWhiteSpace(existingSession.AccessKey))
        {
            _logger.LogWarning(
                "Rejected unattended session registration for uninitialized session ID {SessionId} from connection {ConnectionId}.",
                unattendedSessionId,
                Context.ConnectionId);
            Context.Abort();
            return Task.FromResult(Result.Fail("Session access key is not initialized."));
        }

        var a = Encoding.UTF8.GetBytes(existingSession.AccessKey);
        var b = Encoding.UTF8.GetBytes(accessKey);
        if (a.Length != b.Length || !CryptographicOperations.FixedTimeEquals(a, b))
        {
            _logger.LogWarning(
                "A desktop session tried to take over an existing session, " +
                "but the access key didn't match.");
            Context.Abort();
            var result = Result.Fail("SessionId already exists on the server.");
            return Task.FromResult(result);
        }

        SessionInfo = existingSession;

        SessionInfo.Mode = RemoteControlMode.Unattended;
        SessionInfo.DesktopConnectionId = Context.ConnectionId;
        SessionInfo.StartTime = DateTimeOffset.Now;
        SessionInfo.UnattendedSessionId = unattendedSessionId;
        SessionInfo.AccessKey = accessKey;
        SessionInfo.MachineName = machineName;
        SessionInfo.RequesterName = requesterName;
        SessionInfo.OrganizationName = organizationName;

        return Task.FromResult(Result.Ok());
    }

    public Task SendConnectionFailedToViewers(List<string> viewerIDs)
    {
        var validIds = viewerIDs.Where(id => ViewerList.Contains(id)).ToList();
        if (validIds.Count == 0) return Task.CompletedTask;
        return _viewerHub.Clients.Clients(validIds).ConnectionFailed();
    }

    public Task SendConnectionRequestDenied(string viewerID)
    {
        if (!ViewerList.Contains(viewerID)) return Task.CompletedTask;
        return _viewerHub.Clients.Client(viewerID).ConnectionRequestDenied();
    }

    public async Task SendDesktopStream(IAsyncEnumerable<byte[]> stream, Guid streamId)
    {
        if (!_streamCache.TryGet(streamId, out var existingSignaler) &&
            SessionInfo.StreamId != streamId)
        {
            return;
        }
        using var signaler = existingSignaler ?? _streamCache.GetOrAdd(streamId, key => new StreamSignaler(streamId));
        signaler.DesktopConnectionId = Context.ConnectionId;
        StampStreamOwner(SessionInfo);

        try
        {
            signaler.Stream = stream;
            signaler.ReadySignal.Release();

            // TODO: We can remove the timeout once we implement add a
            // timeout for viewer idle (i.e. no input).
            await signaler.EndSignal.WaitAsync(TimeSpan.FromHours(8));
        }
        finally
        {
            _ = _streamCache.TryRemove(signaler.StreamId, out _);
        }
    }

    public Task SendDtoToViewer(byte[] dto, string viewerId)
    {
        if (!ViewerList.Contains(viewerId)) return Task.CompletedTask;
        return _viewerHub.Clients.Client(viewerId).SendDtoToViewer(dto);
    }

    public Task SendMessageToViewer(string viewerId, string message)
    {
        if (!ViewerList.Contains(viewerId)) return Task.CompletedTask;
        return _viewerHub.Clients.Client(viewerId).ShowMessage(message);
    }

    private async Task RestartScreenCaster()
    {
        SessionInfo.StreamerState = StreamerState.Reconnecting;
        await _viewerHub.Clients.Clients(ViewerList).Reconnecting();

        if (!_agentCache.TryGetConnectionId(SessionInfo.DeviceId, out var agentConnectionId))
        {
            await _viewerHub.Clients
                .Clients(SessionInfo.ViewerList)
                .ShowMessage("Waiting for agent to come online");

            return;
        }

        SessionInfo.AgentConnectionId = agentConnectionId;

        await _agentHub.Clients
                 .Client(SessionInfo.AgentConnectionId)
                 .RestartScreenCaster(
                        [.. SessionInfo.ViewerList],
                        $"{SessionInfo.UnattendedSessionId}",
                        SessionInfo.AccessKey,
                        SessionInfo.UserConnectionId,
                        SessionInfo.RequesterName,
                        SessionInfo.OrganizationName,
                        SessionInfo.OrganizationId);
    }
    private async Task NotifySessionChangedImpl(SessionSwitchReasonEx reason, int currentSessionId)
    {
        if (SessionInfo.RequireConsent)
        {
            // Don't restart if consent wasn't granted on the first request.
            return;
        }

        _logger.LogDebug("Windows session changed during remote control.  " +
            "Reason: {reason}.  " +
            "Current Session ID: {sessionId}.  " +
            "Session Info: {@sessionInfo}",
            reason,
            currentSessionId,
            SessionInfo);

        await _agentHub.Clients
            .Client(SessionInfo.AgentConnectionId)
            .RestartScreenCaster(
                [.. SessionInfo.ViewerList],
                $"{SessionInfo.UnattendedSessionId}",
                SessionInfo.AccessKey,
                SessionInfo.UserConnectionId,
                SessionInfo.RequesterUserName,
                SessionInfo.OrganizationName,
                SessionInfo.OrganizationId);
    }
}
