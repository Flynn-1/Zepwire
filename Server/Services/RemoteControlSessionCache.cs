using Zepwire.Server.Models;
using Zepwire.Shared.Services;
using System.Collections.Concurrent;
using System.Diagnostics.CodeAnalysis;
using System.Text.Json;
using Microsoft.Extensions.Caching.Distributed;

namespace Zepwire.Server.Services;

/// <summary>
/// A cache containing all active remote control sessions.
/// </summary>
public interface IRemoteControlSessionCache
{
    IEnumerable<RemoteControlSession> Sessions { get; }
    RemoteControlSession AddOrUpdate(string sessionId, RemoteControlSession session);
    RemoteControlSession AddOrUpdate(
        string sessionId,
        RemoteControlSession session,
        Func<string, RemoteControlSession, RemoteControlSession> updateFactory);

    RemoteControlSession GetOrAdd(string sessionId, Func<string, RemoteControlSession> valueFactory);
    Task RemoveExpiredSessions();
    bool TryAdd(string sessionId, RemoteControlSession session);

    bool TryGetValue(string sessionId, [NotNullWhen(true)] out RemoteControlSession? session);
    bool TryRemove(string sessionId, [NotNullWhen(true)] out RemoteControlSession? session);

    /// <summary>
    /// True when the viewer connection is attached to a session whose agent
    /// connection matches. Checks L1 first, then the distributed viewer
    /// index so it works when the session lives on another instance.
    /// </summary>
    bool IsViewerInSessionForAgent(string agentConnectionId, string viewerConnectionId);
}

/// <summary>
/// Session cache with a distributed (Redis) L2 so any server instance can
/// find, route to, and re-attach sessions created on another instance.
/// L1 is the local working set; every registration and mutation writes a
/// serializable snapshot through to the distributed cache (fire-and-forget,
/// mirroring <see cref="AgentHubSessionCache"/>). In single-node mode the
/// distributed cache is the in-memory fallback and behaviour is unchanged.
/// </summary>
internal class RemoteControlSessionCache : IRemoteControlSessionCache
{
    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        PropertyNameCaseInsensitive = true
    };

    private const string SessionKeyPrefix = "rc_session_";
    private static readonly TimeSpan SessionTtl = TimeSpan.FromHours(12);

    private readonly ConcurrentDictionary<string, RemoteControlSession> _sessions = new();
    // ConcurrentDictionary's AddOrUpdate and GetOrAdd are not atomic operations,
    // so we need to use an outer lock.
    private readonly object _sessionsLock = new();

    private readonly ILogger<RemoteControlSessionCache> _logger;
    private readonly ISystemTime _systemTime;
    private readonly IDistributedCache _distributedCache;
    private readonly StackExchange.Redis.IConnectionMultiplexer? _redis;

    public RemoteControlSessionCache(
        ISystemTime systemTime,
        ILogger<RemoteControlSessionCache> logger,
        IDistributedCache distributedCache,
        StackExchange.Redis.IConnectionMultiplexer? redis = null)
    {
        _systemTime = systemTime;
        _logger = logger;
        _distributedCache = distributedCache;
        _redis = redis;
    }

    private static string SessionKey(string sessionId) => $"{SessionKeyPrefix}{sessionId}";

    private static DistributedCacheEntryOptions CacheEntryOptions() => new()
    {
        AbsoluteExpirationRelativeToNow = SessionTtl
    };

    private void WireSession(RemoteControlSession session, string sessionId)
    {
        session.ChangedCallback = s => WriteThrough(sessionId, s);
        if (!session.IsReady)
        {
            session.ReadyPoller = ct => PollReadyAsync(sessionId, ct);
        }
    }

    private void WriteThrough(string sessionId, RemoteControlSession session)
    {
        _ = Task.Run(async () =>
        {
            try
            {
                var bytes = JsonSerializer.SerializeToUtf8Bytes(session.ToDto(), JsonOptions);
                await _distributedCache.SetAsync(SessionKey(sessionId), bytes, CacheEntryOptions());

                // Reverse index: viewer connection -> session IDs, so any
                // instance can authorize agent->viewer traffic without
                // scanning every session.
                if (_redis is { IsConnected: true })
                {
                    var db = _redis.GetDatabase();
                    foreach (var viewerConnectionId in session.ViewerList)
                    {
                        var setKey = ViewerSetKey(viewerConnectionId);
                        await db.SetAddAsync(setKey, sessionId);
                        await db.KeyExpireAsync(setKey, SessionTtl);
                    }
                }
            }
            catch
            {
                // Distributed cache unavailable (single-node w/o Redis); L1 remains authoritative.
            }
        });
    }

    private static string ViewerSetKey(string viewerConnectionId) => $"rc_viewers_{viewerConnectionId}";

    public bool IsViewerInSessionForAgent(string agentConnectionId, string viewerConnectionId)
    {
        if (string.IsNullOrWhiteSpace(agentConnectionId) || string.IsNullOrWhiteSpace(viewerConnectionId))
        {
            return false;
        }

        // Fast path: local sessions.
        foreach (var session in _sessions.Values)
        {
            if (string.Equals(session.AgentConnectionId, agentConnectionId, StringComparison.Ordinal) &&
                session.ContainsViewer(viewerConnectionId))
            {
                return true;
            }
        }

        // Cross-instance: resolve via the viewer reverse index.
        if (_redis is { IsConnected: true })
        {
            try
            {
                var db = _redis.GetDatabase();
                var sessionIds = db.SetMembers(ViewerSetKey(viewerConnectionId));
                foreach (var sid in sessionIds)
                {
                    if (TryGetValue(sid.ToString(), out var session) &&
                        string.Equals(session.AgentConnectionId, agentConnectionId, StringComparison.Ordinal) &&
                        session.ContainsViewer(viewerConnectionId))
                    {
                        return true;
                    }
                }
            }
            catch
            {
                // Redis unavailable — L1 result stands.
            }
        }

        return false;
    }

    private async Task<bool> PollReadyAsync(string sessionId, CancellationToken cancellationToken)
    {
        while (!cancellationToken.IsCancellationRequested)
        {
            try
            {
                var bytes = await _distributedCache.GetAsync(SessionKey(sessionId), cancellationToken);
                if (bytes is { Length: > 0 })
                {
                    var dto = JsonSerializer.Deserialize<RemoteControlSessionDto>(bytes, JsonOptions);
                    if (dto is { IsReady: true })
                    {
                        return true;
                    }
                }
            }
            catch (OperationCanceledException)
            {
                throw;
            }
            catch
            {
                // Transient cache failure — keep polling until timeout.
            }

            await Task.Delay(250, cancellationToken);
        }

        return false;
    }

    private bool TryLoadFromDistributedCache(string sessionId, [NotNullWhen(true)] out RemoteControlSession? session)
    {
        session = null;
        try
        {
            var bytes = _distributedCache.GetAsync(SessionKey(sessionId)).GetAwaiter().GetResult();
            if (bytes is not { Length: > 0 })
            {
                return false;
            }

            var dto = JsonSerializer.Deserialize<RemoteControlSessionDto>(bytes, JsonOptions);
            if (dto is null)
            {
                return false;
            }

            session = RemoteControlSession.FromDto(dto);
            WireSession(session, sessionId);
            _sessions.TryAdd(sessionId, session);
            return true;
        }
        catch
        {
            return false;
        }
    }

    public IEnumerable<RemoteControlSession> Sessions => _sessions.Values;
    public RemoteControlSession AddOrUpdate(string sessionId, RemoteControlSession session)
    {
        lock (_sessionsLock)
        {
            return AddOrUpdate(sessionId, session, (k, v) =>
            {
                v.Dispose();
                return session;
            });
        }
    }

    public RemoteControlSession AddOrUpdate(
        string sessionId,
        RemoteControlSession session,
        Func<string, RemoteControlSession, RemoteControlSession> updateFactory)
    {
        lock (_sessionsLock)
        {
            if (_sessions.ContainsKey(sessionId))
            {
                var newValue = updateFactory(sessionId, _sessions[sessionId]);
                _sessions[sessionId] = newValue;
                WireSession(newValue, sessionId);
                WriteThrough(sessionId, newValue);
                return newValue;
            }

            _sessions[sessionId] = session;
            WireSession(session, sessionId);
            WriteThrough(sessionId, session);
            return session;
        }
    }

    public RemoteControlSession GetOrAdd(string sessionId, Func<string, RemoteControlSession> valueFactory)
    {
        lock (_sessionsLock)
        {
            if (_sessions.TryGetValue(sessionId, out var existing))
            {
                return existing;
            }

            var created = valueFactory(sessionId);
            _sessions[sessionId] = created;
            WireSession(created, sessionId);
            WriteThrough(sessionId, created);
            return created;
        }
    }

    public Task RemoveExpiredSessions()
    {
        var expiredSessions = new List<RemoteControlSession>();
        var expiredIds = new List<string>();

        lock (_sessionsLock)
        {
            var unattendedCutoff = _systemTime.Now.AddMinutes(-1);
            var attendedCutoff = _systemTime.Now.AddMinutes(-15); // 15-minute inactivity TTL for attended sessions
            foreach (var session in _sessions)
            {
                if (session.Value.Mode is RemoteControlMode.Unattended or RemoteControlMode.Unknown &&
                    session.Value.ViewerList.Count == 0 &&
                    session.Value.Created < unattendedCutoff)
                {
                    if (_sessions.TryRemove(session.Key, out var expiredSession))
                    {
                        expiredSessions.Add(expiredSession);
                        expiredIds.Add(session.Key);
                    }
                }
                else if (session.Value.Mode == RemoteControlMode.Attended &&
                         session.Value.ViewerList.Count == 0 &&
                         session.Value.Created < attendedCutoff)
                {
                    if (_sessions.TryRemove(session.Key, out var expiredSession))
                    {
                        expiredSessions.Add(expiredSession);
                        expiredIds.Add(session.Key);
                    }
                }
            }
        }

        foreach (var expiredSession in expiredSessions)
        {
            _logger.LogWarning("Removing expired remote control session: ID={id}, Created={created}", 
                expiredSession.UnattendedSessionId, expiredSession.Created);
            try
            {
                expiredSession.Dispose();
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Error disposing expired session ID {id}.", expiredSession.UnattendedSessionId);
            }
        }

        foreach (var expiredId in expiredIds)
        {
            var key = SessionKey(expiredId);
            _ = Task.Run(async () =>
            {
                try
                {
                    await _distributedCache.RemoveAsync(key);
                }
                catch
                {
                    // TTL will expire the entry naturally.
                }
            });
        }

        return Task.CompletedTask;
    }

    public bool TryAdd(string sessionId, RemoteControlSession session)
    {
        lock (_sessionsLock)
        {
            if (_sessions.ContainsKey(sessionId))
            {
                return false;
            }

            var added = _sessions.TryAdd(sessionId, session);
            if (added)
            {
                WireSession(session, sessionId);
                WriteThrough(sessionId, session);
            }
            return added;
        }
    }

    public bool TryGetValue(string sessionId, [NotNullWhen(true)] out RemoteControlSession? session)
    {
        lock (_sessionsLock)
        {
            if (_sessions.TryGetValue(sessionId, out session))
            {
                return true;
            }
        }

        // L1 miss — another instance may own this session.
        return TryLoadFromDistributedCache(sessionId, out session);
    }

    public bool TryRemove(string sessionId, [NotNullWhen(true)] out RemoteControlSession? session)
    {
        lock (_sessionsLock)
        {
            if (_sessions.TryRemove(sessionId, out session))
            {
                try
                {
                    session.Dispose();
                }
                catch (Exception ex)
                {
                    _logger.LogError(ex, "Error disposing RemoteControlSession ID {id}.", sessionId);
                }

                var key = SessionKey(sessionId);
                _ = Task.Run(async () =>
                {
                    try
                    {
                        await _distributedCache.RemoveAsync(key);
                    }
                    catch
                    {
                        // TTL will expire the entry naturally.
                    }
                });

                return true;
            }
        }
        return false;
    }

}
