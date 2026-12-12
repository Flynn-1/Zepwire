using Zepwire.Server.Enums;
using Zepwire.Server.Services;
using Zepwire.Shared.Helpers;

namespace Zepwire.Server.Models;

/// <summary>
/// Contains data related to a remote control session.  Consuming projects
/// are expected to derive a class from this and add project-specific properties.
/// They should add these derived classes to<see cref="IRemoteControlSessionCache"/>
/// when sessions are created.
/// </summary>
public class RemoteControlSession : IDisposable
{
    private readonly object _stateLock = new();
    private TaskCompletionSource<bool> _sessionReadyTcs = new(TaskCreationOptions.RunContinuationsAsynchronously);
    private bool _disposedValue;
    private StreamerState _streamerState;

    public RemoteControlSession()
    {
        Created = DateTimeOffset.Now;
    }
    public string AccessKey { get; internal set; } = string.Empty;
    public string AgentConnectionId { get; set; } = string.Empty;
    public string AttendedSessionId { get; set; } = string.Empty;
    public DateTimeOffset Created { get; internal set; }
    public string DesktopConnectionId { get; internal set; } = string.Empty;
    public string DeviceId { get; set; } = string.Empty;
    public DateTimeOffset LastStateChange { get; private set; } = DateTimeOffset.Now;
    public string MachineName { get; internal set; } = string.Empty;
    public string SerialNumber { get; set; } = string.Empty;
    public RemoteControlMode Mode { get; internal set; }
    /// <summary>
    /// Whether to notify the user via system notification when a remote
    /// control session has started.
    /// </summary>
    public bool NotifyUserOnStart { get; set; } = true;

    public string OrganizationId { get; set; } = string.Empty;
    public string OrganizationName { get; internal set; } = string.Empty;
    public string RelativeAccessUri => $"/Viewer?mode=Unattended&sessionId={UnattendedSessionId}&accessKey={AccessKey}&viewonly=False";
    public string RequesterName { get; set; } = string.Empty;
    public string RequesterUserName { get; internal set; } = string.Empty;
    /// <summary>
    /// Whether the remote control session requires the end user's consent
    /// before the view can connect.
    /// </summary>
    public bool RequireConsent { get; set; }

    /// <summary>
    /// Whether viewing this session requires the user to be authenticated.
    /// </summary>
    public bool RequireAuthentication { get; set; } = true;

    public DateTimeOffset StartTime { get; internal set; }

    /// <summary>
    /// Current state of the streamer (desktop process) that's associated
    /// with this session.
    /// </summary>
    public StreamerState StreamerState
    {
        get => _streamerState;
        set
        {
            _streamerState = value;
            LastStateChange = DateTimeOffset.Now;
            NotifyChanged();
        }
    }

    /// <summary>
    /// Persisted mirror of the ready signal so other server instances can
    /// observe readiness via the distributed session cache.
    /// </summary>
    public bool IsReady { get; private set; }

    /// <summary>
    /// Instance that owns the live desktop stream for this session. The
    /// byte stream is instance-bound, so viewers must connect to this
    /// instance to watch. Null until the desktop registers.
    /// </summary>
    public string? StreamOwnerInstanceId { get; internal set; }

    /// <summary>Advertised base URL of the stream-owning instance.</summary>
    public string? StreamOwnerUrl { get; internal set; }

    /// <summary>
    /// Relay assigned to carry this session's media stream, chosen by
    /// lowest-latency scoring. Null when no relay is in use (direct
    /// server streaming fallback).
    /// </summary>
    public string? RelayId { get; internal set; }
    public string? RelayUrl { get; internal set; }

    /// <summary>
    /// Desktop's RSA public key (PEM) for end-to-end media encryption.
    /// Null until the desktop registers it.
    /// </summary>
    public string? DesktopPublicKeyPem { get; internal set; }

    /// <summary>
    /// Viewer-measured relay round-trip times (relay URL -> milliseconds),
    /// reported at join time for lowest-latency relay selection. Transient:
    /// not persisted to the distributed cache.
    /// </summary>
    internal Dictionary<string, long> ViewerRelayRtts { get; set; } = new();

    /// <summary>
    /// Invoked after mutations so the session cache can write the updated
    /// snapshot to the distributed cache. Set by the cache; null when the
    /// session is not tracked.
    /// </summary>
    internal Action<RemoteControlSession>? ChangedCallback { get; set; }

    /// <summary>
    /// Cross-instance ready poller injected by the cache for sessions
    /// materialized from the distributed cache. Returns true once the
    /// persisted snapshot reports ready.
    /// </summary>
    internal Func<CancellationToken, Task<bool>>? ReadyPoller { get; set; }

    internal void NotifyChanged() => ChangedCallback?.Invoke(this);

    public bool AddViewer(string connectionId)
    {
        var added = ViewerList.Add(connectionId);
        if (added)
        {
            NotifyChanged();
        }
        return added;
    }

    public bool RemoveViewer(string connectionId)
    {
        var removed = ViewerList.Remove(connectionId);
        if (removed)
        {
            NotifyChanged();
        }
        return removed;
    }

    public bool ContainsViewer(string connectionId) => ViewerList.Contains(connectionId);

    public Guid StreamId { get; internal set; }
    public Guid UnattendedSessionId { get; set; }
    public string UserConnectionId { get; set; } = string.Empty;

    /// <summary>
    /// Contains a collection of viewer SignalR connection IDs.
    /// </summary>
    public HashSet<string> ViewerList { get; private set; } = new();

    public bool ViewOnly { get; set; }
    /// <summary>
    /// Creates a new session based off this existing one, but with
    /// a new UnattendedSessionId, AccessKey, and an independent ready signal.
    /// </summary>
    /// <returns></returns>
    public RemoteControlSession CreateNew()
    {
        if (Mode != RemoteControlMode.Unattended)
        {
            throw new InvalidOperationException("Only available in unattended mode.");
        }

        var clone = (RemoteControlSession)MemberwiseClone();
        clone.Created = DateTimeOffset.Now;
        clone.UnattendedSessionId = Guid.NewGuid();
        clone.AccessKey = RandomGenerator.GenerateAccessKey();
        clone.ViewerList = new();
        clone.ViewOnly = false;
        clone.IsReady = false;
        clone.StreamOwnerInstanceId = null;
        clone.StreamOwnerUrl = null;
        clone.RelayId = null;
        clone.RelayUrl = null;
        clone.DesktopPublicKeyPem = null;
        clone.ChangedCallback = null;
        clone.ReadyPoller = null;
        clone._sessionReadyTcs = new(TaskCreationOptions.RunContinuationsAsynchronously);
        return clone;
    }

    public void Dispose()
    {
        // Do not change this code. Put cleanup code in 'Dispose(bool disposing)' method
        Dispose(disposing: true);
        GC.SuppressFinalize(this);
    }

    public async Task<bool> WaitForSessionReady(TimeSpan waitTime)
    {
        if (IsReady)
        {
            return true;
        }

        if (ReadyPoller != null)
        {
            try
            {
                using var cts = new CancellationTokenSource(waitTime);
                return await ReadyPoller(cts.Token).ConfigureAwait(false);
            }
            catch (OperationCanceledException)
            {
                return IsReady;
            }
            catch (Exception)
            {
                return false;
            }
        }

        Task<bool> task;
        lock (_stateLock)
        {
            task = _sessionReadyTcs.Task;
        }

        try
        {
            return await task.WaitAsync(waitTime).ConfigureAwait(false);
        }
        catch (TimeoutException)
        {
            return false;
        }
        catch (Exception)
        {
            return false;
        }
    }

    public async Task<bool> WaitForSessionReady(CancellationToken cancellationToken)
    {
        if (IsReady)
        {
            return true;
        }

        if (ReadyPoller != null)
        {
            try
            {
                return await ReadyPoller(cancellationToken).ConfigureAwait(false);
            }
            catch (OperationCanceledException)
            {
                return false;
            }
            catch (Exception)
            {
                return false;
            }
        }

        Task<bool> task;
        lock (_stateLock)
        {
            task = _sessionReadyTcs.Task;
        }

        try
        {
            return await task.WaitAsync(cancellationToken).ConfigureAwait(false);
        }
        catch (OperationCanceledException)
        {
            return false;
        }
        catch (Exception)
        {
            return false;
        }
    }

    internal void SetSessionReadyState(bool isReady)
    {
        lock (_stateLock)
        {
            IsReady = isReady;
            if (isReady)
            {
                _sessionReadyTcs.TrySetResult(true);
            }
            else
            {
                if (_sessionReadyTcs.Task.IsCompleted)
                {
                    _sessionReadyTcs = new(TaskCreationOptions.RunContinuationsAsynchronously);
                }
            }
        }
        NotifyChanged();
    }

    /// <summary>
    /// Serializable snapshot for the distributed session cache. The live
    /// object holds non-serializable state (TCS, locks); this DTO carries
    /// everything another instance needs to route and re-attach.
    /// </summary>
    public RemoteControlSessionDto ToDto() => new()
    {
        AccessKey = AccessKey,
        AgentConnectionId = AgentConnectionId,
        AttendedSessionId = AttendedSessionId,
        Created = Created,
        DesktopConnectionId = DesktopConnectionId,
        DeviceId = DeviceId,
        IsReady = IsReady,
        LastStateChange = LastStateChange,
        MachineName = MachineName,
        Mode = Mode,
        NotifyUserOnStart = NotifyUserOnStart,
        OrganizationId = OrganizationId,
        OrganizationName = OrganizationName,
        DesktopPublicKeyPem = DesktopPublicKeyPem,
        RelayId = RelayId,
        RelayUrl = RelayUrl,
        RequesterName = RequesterName,
        RequesterUserName = RequesterUserName,
        RequireConsent = RequireConsent,
        RequireAuthentication = RequireAuthentication,
        SerialNumber = SerialNumber,
        StartTime = StartTime,
        StreamOwnerInstanceId = StreamOwnerInstanceId,
        StreamOwnerUrl = StreamOwnerUrl,
        StreamerState = StreamerState,
        StreamId = StreamId,
        UnattendedSessionId = UnattendedSessionId,
        UserConnectionId = UserConnectionId,
        ViewerList = ViewerList.ToArray(),
        ViewOnly = ViewOnly
    };

    public static RemoteControlSession FromDto(RemoteControlSessionDto dto)
    {
        var session = new RemoteControlSession
        {
            AccessKey = dto.AccessKey,
            AgentConnectionId = dto.AgentConnectionId,
            AttendedSessionId = dto.AttendedSessionId,
            Created = dto.Created,
            DesktopConnectionId = dto.DesktopConnectionId,
            DesktopPublicKeyPem = dto.DesktopPublicKeyPem,
            DeviceId = dto.DeviceId,
            RelayId = dto.RelayId,
            RelayUrl = dto.RelayUrl,
            LastStateChange = dto.LastStateChange,
            MachineName = dto.MachineName,
            Mode = dto.Mode,
            NotifyUserOnStart = dto.NotifyUserOnStart,
            OrganizationId = dto.OrganizationId,
            OrganizationName = dto.OrganizationName,
            RequesterName = dto.RequesterName,
            RequesterUserName = dto.RequesterUserName,
            RequireConsent = dto.RequireConsent,
            RequireAuthentication = dto.RequireAuthentication,
            SerialNumber = dto.SerialNumber,
            StartTime = dto.StartTime,
            StreamOwnerInstanceId = dto.StreamOwnerInstanceId,
            StreamOwnerUrl = dto.StreamOwnerUrl,
            StreamId = dto.StreamId,
            UnattendedSessionId = dto.UnattendedSessionId,
            UserConnectionId = dto.UserConnectionId,
            ViewOnly = dto.ViewOnly
        };
        session.ViewerList = new HashSet<string>(dto.ViewerList ?? []);
        // Bypass the setter's clock update so the persisted timestamp survives.
        session._streamerState = dto.StreamerState;
        if (dto.IsReady)
        {
            session.SetSessionReadyState(true);
        }
        return session;
    }

    protected virtual void Dispose(bool disposing)
    {
        if (!_disposedValue)
        {
            if (disposing)
            {
                lock (_stateLock)
                {
                    _sessionReadyTcs.TrySetCanceled();
                }
            }
            _disposedValue = true;
        }
    }
}

/// <summary>Serializable snapshot of <see cref="RemoteControlSession"/> for the distributed cache.</summary>
public class RemoteControlSessionDto
{
    public string AccessKey { get; set; } = string.Empty;
    public string AgentConnectionId { get; set; } = string.Empty;
    public string AttendedSessionId { get; set; } = string.Empty;
    public DateTimeOffset Created { get; set; }
    public string DesktopConnectionId { get; set; } = string.Empty;
    public string? DesktopPublicKeyPem { get; set; }
    public string DeviceId { get; set; } = string.Empty;
    public string? RelayId { get; set; }
    public string? RelayUrl { get; set; }
    public bool IsReady { get; set; }
    public DateTimeOffset LastStateChange { get; set; }
    public string MachineName { get; set; } = string.Empty;
    public RemoteControlMode Mode { get; set; }
    public bool NotifyUserOnStart { get; set; } = true;
    public string OrganizationId { get; set; } = string.Empty;
    public string OrganizationName { get; set; } = string.Empty;
    public string RequesterName { get; set; } = string.Empty;
    public string RequesterUserName { get; set; } = string.Empty;
    public bool RequireConsent { get; set; }
    public bool RequireAuthentication { get; set; } = true;
    public string SerialNumber { get; set; } = string.Empty;
    public DateTimeOffset StartTime { get; set; }
    public string? StreamOwnerInstanceId { get; set; }
    public string? StreamOwnerUrl { get; set; }
    public StreamerState StreamerState { get; set; }
    public Guid StreamId { get; set; }
    public Guid UnattendedSessionId { get; set; }
    public string UserConnectionId { get; set; } = string.Empty;
    public string[]? ViewerList { get; set; }
    public bool ViewOnly { get; set; }
}
