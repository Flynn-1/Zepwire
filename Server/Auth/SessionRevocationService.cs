using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using StackExchange.Redis;
using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Linq;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;
using Zepwire.Server.Data;
using Zepwire.Shared.Entities;

namespace Zepwire.Server.Auth;

public interface ISessionRevocationService
{
    bool IsRevoked(string sessionId);
    Task RevokeSessionAsync(string sessionId);
    bool IsUserSessionRevoked(string userId, DateTimeOffset? issuedUtc);
    Task RevokeUserSessionsAsync(string userId);
}

/// <summary>
/// Backward-compatibility alias for ISessionRevocationService.
/// </summary>
public interface IBloomFilterRevocationService : ISessionRevocationService
{
}

/// <summary>
/// Distributed session revocation service.
/// Keeps a local in-memory cache of revoked session IDs per web API node for sub-millisecond RAM verification,
/// synchronized across cluster nodes via Redis Pub/Sub.
/// </summary>
public class SessionRevocationService : BackgroundService, ISessionRevocationService, IBloomFilterRevocationService
{
    private const string ChannelName = "zepwire:session:revocation";
    private const string UserRevokePrefix = "user_cutoff:";
    private static readonly Guid DbCutoffsRecordKey = new(
        SHA256.HashData(Encoding.UTF8.GetBytes("Zepwire:SessionRevokeCutoffs:v1"))[..16]);
    private readonly SemaphoreSlim _dbPersistLock = new(1, 1);
    private readonly ConcurrentDictionary<string, DateTime> _revokedSessions = new();
    private readonly ConcurrentDictionary<string, DateTimeOffset> _userRevocationCutoffs = new();
    private readonly IConnectionMultiplexer? _redis;
    private readonly IAppDbFactory? _dbFactory;
    private readonly ILogger<SessionRevocationService> _logger;

    public SessionRevocationService(
        ILogger<SessionRevocationService> logger,
        IConnectionMultiplexer? redis = null,
        IAppDbFactory? dbFactory = null)
    {
        _logger = logger;
        _redis = redis;
        _dbFactory = dbFactory;
    }

    public bool IsRevoked(string sessionId)
    {
        if (string.IsNullOrEmpty(sessionId)) return false;

        if (_revokedSessions.TryGetValue(sessionId, out var expiry))
        {
            if (DateTime.UtcNow < expiry)
            {
                return true;
            }
            // Evict expired entry from local memory
            _revokedSessions.TryRemove(sessionId, out _);
        }
        return false;
    }

    public async Task RevokeSessionAsync(string sessionId)
    {
        if (string.IsNullOrEmpty(sessionId)) return;

        var expiry = DateTime.UtcNow.AddHours(25);
        _revokedSessions[sessionId] = expiry;

        if (_redis != null && _redis.IsConnected)
        {
            try
            {
                var sub = _redis.GetSubscriber();
                await sub.PublishAsync(RedisChannel.Literal(ChannelName), sessionId);
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Failed to publish session revocation to Redis Pub/Sub for session {SessionId}", sessionId);
            }
        }
    }

    public bool IsUserSessionRevoked(string userId, DateTimeOffset? issuedUtc)
    {
        if (string.IsNullOrEmpty(userId)) return false;

        if (_userRevocationCutoffs.TryGetValue(userId, out var cutoff))
        {
            if (!issuedUtc.HasValue || issuedUtc.Value <= cutoff)
            {
                return true;
            }
        }
        return false;
    }

    public async Task RevokeUserSessionsAsync(string userId)
    {
        if (string.IsNullOrEmpty(userId)) return;

        var now = DateTimeOffset.UtcNow;
        _userRevocationCutoffs[userId] = now;

        if (_dbFactory != null)
        {
            await _dbPersistLock.WaitAsync();
            try
            {
                using var db = _dbFactory.GetContext();
                var minValidMs = DateTimeOffset.UtcNow.AddHours(-25).ToUnixTimeMilliseconds();
                var map = new Dictionary<string, long>();
                foreach (var kv in _userRevocationCutoffs)
                {
                    var ms = kv.Value.ToUnixTimeMilliseconds();
                    if (ms >= minValidMs)
                    {
                        map[kv.Key] = ms;
                    }
                }
                var json = JsonSerializer.Serialize(map);
                var record = await db.KeyValueRecords.FindAsync(DbCutoffsRecordKey);
                if (record == null)
                {
                    await db.KeyValueRecords.AddAsync(new KeyValueRecord { Key = DbCutoffsRecordKey, Value = json });
                }
                else
                {
                    record.Value = json;
                }
                await db.SaveChangesAsync();
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Failed to persist session revocation cutoff for user {UserId}", userId);
            }
            finally
            {
                _dbPersistLock.Release();
            }
        }

        if (_redis != null && _redis.IsConnected)
        {
            try
            {
                var sub = _redis.GetSubscriber();
                await sub.PublishAsync(
                    RedisChannel.Literal(ChannelName),
                    $"{UserRevokePrefix}{userId}:{now.ToUnixTimeMilliseconds()}");
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Failed to publish user revocation cutoff to Redis Pub/Sub for user {UserId}", userId);
            }
        }
    }

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        if (_dbFactory != null)
        {
            try
            {
                using var db = _dbFactory.GetContext();
                var minValidMs = DateTimeOffset.UtcNow.AddHours(-25).ToUnixTimeMilliseconds();
                var record = await db.KeyValueRecords.FindAsync([DbCutoffsRecordKey], stoppingToken);
                if (record != null && !string.IsNullOrWhiteSpace(record.Value))
                {
                    var map = JsonSerializer.Deserialize<Dictionary<string, long>>(record.Value);
                    var loaded = 0;
                    if (map != null)
                    {
                        foreach (var kv in map)
                        {
                            if (kv.Value >= minValidMs)
                            {
                                _userRevocationCutoffs[kv.Key] = DateTimeOffset.FromUnixTimeMilliseconds(kv.Value);
                                loaded++;
                            }
                        }
                    }
                    if (loaded > 0)
                    {
                        _logger.LogInformation("Loaded {Count} persisted session revocation cutoffs from database.", loaded);
                    }
                }
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Failed to load persisted session revocation cutoffs from database.");
            }
        }

        if (_redis == null || !_redis.IsConnected)
        {
            _logger.LogInformation("Redis not connected. Session revocation service running in local single-node mode.");
            return;
        }

        try
        {
            var sub = _redis.GetSubscriber();
            await sub.SubscribeAsync(RedisChannel.Literal(ChannelName), (channel, message) =>
            {
                var payload = message.ToString();
                if (string.IsNullOrEmpty(payload)) return;

                if (payload.StartsWith(UserRevokePrefix, StringComparison.Ordinal))
                {
                    var rest = payload.Substring(UserRevokePrefix.Length);
                    var sep = rest.LastIndexOf(':');
                    if (sep > 0 &&
                        long.TryParse(rest.Substring(sep + 1), out var ms))
                    {
                        var uid = rest.Substring(0, sep);
                        _userRevocationCutoffs[uid] = DateTimeOffset.FromUnixTimeMilliseconds(ms);
                    }
                    return;
                }

                _revokedSessions[payload] = DateTime.UtcNow.AddHours(25);
                _logger.LogDebug("Received session revocation signal for {SessionId}", payload);
            });
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Error subscribing to Redis revocation Pub/Sub channel.");
        }
    }
}

/// <summary>
/// Alias class for backward-compatibility.
/// </summary>
public class BloomFilterRevocationService : SessionRevocationService
{
    public BloomFilterRevocationService(ILogger<SessionRevocationService> logger, IConnectionMultiplexer? redis = null)
        : base(logger, redis)
    {
    }
}
