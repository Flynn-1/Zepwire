using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using StackExchange.Redis;
using System;
using System.Collections.Concurrent;
using System.Threading;
using System.Threading.Tasks;

namespace Zepwire.Server.Auth;

public interface ISessionRevocationService
{
    bool IsRevoked(string sessionId);
    Task RevokeSessionAsync(string sessionId);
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
    private readonly ConcurrentDictionary<string, DateTime> _revokedSessions = new();
    private readonly IConnectionMultiplexer? _redis;
    private readonly ILogger<SessionRevocationService> _logger;

    public SessionRevocationService(ILogger<SessionRevocationService> logger, IConnectionMultiplexer? redis = null)
    {
        _logger = logger;
        _redis = redis;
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

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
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
                var sessionId = message.ToString();
                if (!string.IsNullOrEmpty(sessionId))
                {
                    _revokedSessions[sessionId] = DateTime.UtcNow.AddHours(25);
                    _logger.LogDebug("Received session revocation signal for {SessionId}", sessionId);
                }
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
