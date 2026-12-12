using System.Collections.Concurrent;
using System.Diagnostics.CodeAnalysis;
using System.Text.Json;
using Microsoft.Extensions.Caching.Distributed;
using StackExchange.Redis;

namespace Zepwire.Server.Services;

/// <summary>
/// Cross-instance registry entry for a UI circuit. Carries only the fields
/// other instances need for authorization and notification routing; the
/// live circuit object itself stays on its owning instance.
/// </summary>
public record CircuitRegistration(
    string ConnectionId,
    string UserId,
    string OrganizationId,
    bool IsServerAdmin,
    string InstanceId);

public interface ICircuitManager
{
    ICollection<CircuitRegistration> Registrations { get; }
    bool TryAddRegistration(CircuitRegistration registration);
    bool TryRemoveRegistration(string connectionId, [NotNullWhen(true)] out CircuitRegistration? registration);
    bool TryGetRegistration(string connectionId, [NotNullWhen(true)] out CircuitRegistration? registration);
}

/// <summary>
/// Tracks UI circuits across instances. L1 holds local circuits; a Redis
/// registry (per-circuit keys + an ID set for enumeration) makes every
/// circuit discoverable from any instance. In single-node mode the
/// distributed cache is the in-memory fallback and behaviour is unchanged.
/// </summary>
public class CircuitManager : ICircuitManager
{
    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        PropertyNameCaseInsensitive = true
    };

    private const string CircuitKeyPrefix = "circuit_";
    private const string CircuitIdsKey = "circuit_ids";
    private static readonly TimeSpan RegistrationTtl = TimeSpan.FromHours(12);

    private readonly ConcurrentDictionary<string, CircuitRegistration> _local = new();
    private readonly IDistributedCache _distributedCache;
    private readonly IConnectionMultiplexer? _redis;

    public CircuitManager(
        IDistributedCache distributedCache,
        IConnectionMultiplexer? redis = null)
    {
        _distributedCache = distributedCache;
        _redis = redis;
    }

    private static string CircuitKey(string connectionId) => $"{CircuitKeyPrefix}{connectionId}";

    private static DistributedCacheEntryOptions CacheEntryOptions() => new()
    {
        AbsoluteExpirationRelativeToNow = RegistrationTtl
    };

    public ICollection<CircuitRegistration> Registrations
    {
        get
        {
            var all = new Dictionary<string, CircuitRegistration>(_local);

            if (_redis is { IsConnected: true })
            {
                try
                {
                    var db = _redis.GetDatabase();
                    var ids = db.SetMembers(CircuitIdsKey);
                    foreach (var id in ids)
                    {
                        var connectionId = id.ToString();
                        if (all.ContainsKey(connectionId))
                        {
                            continue;
                        }

                        var bytes = _distributedCache.GetAsync(CircuitKey(connectionId)).GetAwaiter().GetResult();
                        if (bytes is { Length: > 0 })
                        {
                            var reg = JsonSerializer.Deserialize<CircuitRegistration>(bytes, JsonOptions);
                            if (reg is not null)
                            {
                                all[connectionId] = reg;
                            }
                        }
                    }
                }
                catch
                {
                    // Redis unavailable — local registrations remain authoritative.
                }
            }

            return all.Values.ToList();
        }
    }

    public bool TryAddRegistration(CircuitRegistration registration)
    {
        var added = _local.TryAdd(registration.ConnectionId, registration);

        _ = Task.Run(async () =>
        {
            try
            {
                var bytes = JsonSerializer.SerializeToUtf8Bytes(registration, JsonOptions);
                await _distributedCache.SetAsync(CircuitKey(registration.ConnectionId), bytes, CacheEntryOptions());
                if (_redis is { IsConnected: true })
                {
                    await _redis.GetDatabase().SetAddAsync(CircuitIdsKey, registration.ConnectionId);
                }
            }
            catch
            {
                // Distributed cache unavailable; L1 remains authoritative.
            }
        });

        return added;
    }

    public bool TryRemoveRegistration(string connectionId, [NotNullWhen(true)] out CircuitRegistration? registration)
    {
        var removed = _local.TryRemove(connectionId, out registration);

        _ = Task.Run(async () =>
        {
            try
            {
                await _distributedCache.RemoveAsync(CircuitKey(connectionId));
                if (_redis is { IsConnected: true })
                {
                    await _redis.GetDatabase().SetRemoveAsync(CircuitIdsKey, connectionId);
                }
            }
            catch
            {
                // TTL will expire the entry naturally.
            }
        });

        return removed;
    }

    public bool TryGetRegistration(string connectionId, [NotNullWhen(true)] out CircuitRegistration? registration)
    {
        if (_local.TryGetValue(connectionId, out registration))
        {
            return true;
        }

        try
        {
            var bytes = _distributedCache.GetAsync(CircuitKey(connectionId)).GetAwaiter().GetResult();
            if (bytes is { Length: > 0 })
            {
                registration = JsonSerializer.Deserialize<CircuitRegistration>(bytes, JsonOptions);
                if (registration is not null)
                {
                    _local.TryAdd(connectionId, registration);
                    return true;
                }
            }
        }
        catch
        {
            // Distributed cache unavailable — treat as absent.
        }

        registration = null;
        return false;
    }
}
