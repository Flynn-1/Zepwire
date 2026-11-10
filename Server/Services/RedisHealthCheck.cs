using Microsoft.Extensions.Diagnostics.HealthChecks;
using StackExchange.Redis;

namespace Zepwire.Server.Services;

/// <summary>
/// Health check for the Redis connection used by multi-instance deployments
/// (SignalR backplane, distributed cache, DataProtection key persistence).
/// Reports Healthy when Redis is not configured (single-node fallback mode).
/// </summary>
public class RedisHealthCheck : IHealthCheck
{
    private readonly IConnectionMultiplexer? _redis;

    public RedisHealthCheck(IConnectionMultiplexer? redis = null)
    {
        _redis = redis;
    }

    public async Task<HealthCheckResult> CheckHealthAsync(
        HealthCheckContext context,
        CancellationToken cancellationToken = default)
    {
        if (_redis is null)
        {
            // No Redis configured: single-node deployment, not applicable.
            return HealthCheckResult.Healthy("Redis not configured (single-node mode)");
        }

        if (!_redis.IsConnected)
        {
            return HealthCheckResult.Degraded("Redis is not connected (multi-instance state degraded)");
        }

        try
        {
            var db = _redis.GetDatabase();
            await db.PingAsync();
        }
        catch (Exception ex)
        {
            return HealthCheckResult.Degraded("Redis ping failed (multi-instance state degraded)", ex);
        }

        return HealthCheckResult.Healthy("Redis is connected");
    }
}
