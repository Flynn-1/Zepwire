using System.Text.Json;
using Microsoft.Extensions.Caching.Distributed;
using StackExchange.Redis;

namespace Zepwire.Server.Services.Relay;

/// <summary>Snapshot of one registered media relay.</summary>
public sealed record RelayInfo(
    string Id,
    string Url,
    string Region,
    bool Draining,
    int ActiveSessions,
    long TotalSessions,
    double ThroughputBytesPerSecond,
    double CpuPercent);

/// <summary>
/// Reads live relay registrations from Redis. Relays heartbeat every few
/// seconds with a short TTL, so dead relays disappear automatically.
/// Returns an empty list when Redis is not configured (single-instance
/// deployments keep using direct server streaming).
/// </summary>
public interface IRelayRegistryReader
{
    Task<IReadOnlyList<RelayInfo>> GetRelaysAsync(CancellationToken cancellationToken = default);
}

public sealed class RelayRegistryReader : IRelayRegistryReader
{
    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        PropertyNameCaseInsensitive = true
    };

    private readonly IDistributedCache _cache;
    private readonly IConnectionMultiplexer? _redis;
    private readonly ILogger<RelayRegistryReader> _logger;

    public RelayRegistryReader(
        IDistributedCache cache,
        ILogger<RelayRegistryReader> logger,
        IConnectionMultiplexer? redis = null)
    {
        _cache = cache;
        _logger = logger;
        _redis = redis;
    }

    public async Task<IReadOnlyList<RelayInfo>> GetRelaysAsync(CancellationToken cancellationToken = default)
    {
        if (_redis is not { IsConnected: true })
        {
            return [];
        }

        try
        {
            var db = _redis.GetDatabase();
            var ids = await db.SetMembersAsync("relay_ids");
            var results = new List<RelayInfo>();

            foreach (var id in ids)
            {
                var bytes = await _cache.GetAsync($"relay:{id}", cancellationToken);
                if (bytes is not { Length: > 0 })
                {
                    continue;
                }

                var relay = JsonSerializer.Deserialize<RelayInfo>(bytes, JsonOptions);
                if (relay is not null && !string.IsNullOrWhiteSpace(relay.Url))
                {
                    results.Add(relay);
                }
            }

            return results;
        }
        catch (Exception ex)
        {
            _logger.LogWarning(ex, "Failed to read relay registry; falling back to direct streaming.");
            return [];
        }
    }
}
