using Zepwire.Shared.Entities;
using System.Collections.Concurrent;
using System.Diagnostics.CodeAnalysis;
using Microsoft.Extensions.Caching.Distributed;
using System.Text.Json;

namespace Zepwire.Server.Services;

public interface IAgentHubSessionCache
{
    void AddOrUpdateByConnectionId(string connectionId, Device device);
    IEnumerable<string> FilterDevicesByOnlineStatus(IEnumerable<string> deviceIds, bool isOnline);

    ICollection<Device> GetAllDevices();
    IEnumerable<string> GetConnectionIdsByDeviceIds(IEnumerable<string> deviceIds);
    bool TryGetByDeviceId(string deviceId, [NotNullWhen(true)] out Device? device);
    bool TryGetByConnectionId(string connectionId, [NotNullWhen(true)] out Device? device);
    bool TryGetConnectionId(string deviceId, [NotNullWhen(true)] out string? serviceConnectionId);
    bool TryRemoveByConnectionId(string connectionId, [NotNullWhen(true)] out Device? device);
}

/// <summary>
/// Tracks device → connectionId registrations for the agent hub.
///
/// Multi-instance mode: every registration is written to the distributed
/// cache (Redis) with a TTL so any server instance can route a SignalR
/// message to a device that connected to a different instance (the Redis
/// backplane delivers to the owning node). A local L1 cache avoids a Redis
/// round-trip on the hot path (heartbeats, script dispatch lookups).
///
/// Single-node mode: when no distributed cache is configured (the fallback
/// is <see cref="Microsoft.Extensions.Caching.Memory.MemoryDistributedCache"/>),
/// the L1 dictionaries are the only store and the Redis calls are no-ops.
/// </summary>
public class AgentHubSessionCache : IAgentHubSessionCache
{
    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        PropertyNameCaseInsensitive = true
    };

    // Keys need to be stable across instances; the instance name prefix is
    // applied by the distributed cache registration ("Zepwire_Cache_").
    private const string ConnectionKeyPrefix = "agent_session_conn_";
    private const string DeviceKeyPrefix = "agent_session_device_";
    private static readonly TimeSpan SessionTtl = TimeSpan.FromMinutes(10);

    private readonly ConcurrentDictionary<string, Device> _connectionIdToDeviceLookup = new();
    private readonly ConcurrentDictionary<string, string> _deviceIdToConnectionIdLookup = new();
    private readonly IDistributedCache _distributedCache;

    public AgentHubSessionCache(IDistributedCache distributedCache)
    {
        _distributedCache = distributedCache;
    }

    private static string ConnectionKey(string deviceId) => $"{ConnectionKeyPrefix}{deviceId}";
    private static string DeviceKey(string connectionId) => $"{DeviceKeyPrefix}{connectionId}";

    private static DistributedCacheEntryOptions CacheEntryOptions() => new()
    {
        AbsoluteExpirationRelativeToNow = SessionTtl
    };

    public void AddOrUpdateByConnectionId(string connectionId, Device device)
    {
        _connectionIdToDeviceLookup.AddOrUpdate(connectionId, device, (k, v) => device);
        _deviceIdToConnectionIdLookup.AddOrUpdate(device.ID, connectionId, (k, v) => connectionId);

        // Propagate to the distributed cache so other instances can route to
        // this device. Fire-and-forget: a failed write just means the entry
        // expires naturally and the device is re-registered on next heartbeat.
        _ = Task.Run(async () =>
        {
            try
            {
                await _distributedCache.SetStringAsync(
                    ConnectionKey(device.ID),
                    connectionId,
                    CacheEntryOptions());

                await _distributedCache.SetAsync(
                    DeviceKey(connectionId),
                    JsonSerializer.SerializeToUtf8Bytes(device, JsonOptions),
                    CacheEntryOptions());
            }
            catch
            {
                // Distributed cache unavailable (e.g. single-node w/o Redis);
                // L1 dictionaries remain the source of truth.
            }
        });
    }

    public IEnumerable<string> FilterDevicesByOnlineStatus(IEnumerable<string> deviceIds, bool isOnline)
    {
        foreach (var deviceId in deviceIds)
        {
            var result = TryGetConnectionId(deviceId, out _);
            if (result == isOnline)
            {
                yield return deviceId;
            }
        }
    }

    public ICollection<Device> GetAllDevices() => _connectionIdToDeviceLookup.Values;

    public IEnumerable<string> GetConnectionIdsByDeviceIds(IEnumerable<string> deviceIds)
    {
        foreach (var deviceId in deviceIds)
        {
            if (TryGetConnectionId(deviceId, out var connectionId))
            {
                yield return connectionId;
            }
        }
    }

    public bool TryGetByDeviceId(string deviceId, [NotNullWhen(true)] out Device? device)
    {
        if (_deviceIdToConnectionIdLookup.TryGetValue(deviceId, out var connectionId) &&
            _connectionIdToDeviceLookup.TryGetValue(connectionId, out device))
        {
            return true;
        }

        // L1 miss — try the distributed cache (another instance registered it).
        var cached = _distributedCache.GetStringAsync(ConnectionKey(deviceId)).GetAwaiter().GetResult();
        if (!string.IsNullOrEmpty(cached))
        {
            connectionId = cached;
            var deviceBytes = _distributedCache.GetAsync(DeviceKey(connectionId)).GetAwaiter().GetResult();
            if (deviceBytes is { Length: > 0 })
            {
                try
                {
                    var resolvedDevice = JsonSerializer.Deserialize<Device>(deviceBytes, JsonOptions);
                    if (resolvedDevice is not null)
                    {
                        device = resolvedDevice;
                        _connectionIdToDeviceLookup.AddOrUpdate(connectionId, resolvedDevice, (k, v) => resolvedDevice);
                        _deviceIdToConnectionIdLookup.AddOrUpdate(deviceId, connectionId, (k, v) => connectionId);
                        return true;
                    }
                }
                catch (JsonException)
                {
                    // Corrupt entry — treat as absent; it will expire via TTL.
                }
            }
        }

        device = default;
        return false;
    }

    public bool TryGetByConnectionId(string connectionId, [NotNullWhen(true)] out Device? device)
    {
        return _connectionIdToDeviceLookup.TryGetValue(connectionId, out device);
    }

    public bool TryGetConnectionId(string deviceId, [NotNullWhen(true)] out string? serviceConnectionId)
    {
        if (string.IsNullOrWhiteSpace(deviceId))
        {
            serviceConnectionId = null;
            return false;
        }

        if (_deviceIdToConnectionIdLookup.TryGetValue(deviceId, out serviceConnectionId))
        {
            return true;
        }

        var cached = _distributedCache.GetStringAsync(ConnectionKey(deviceId)).GetAwaiter().GetResult();
        if (!string.IsNullOrEmpty(cached))
        {
            serviceConnectionId = cached;
            _deviceIdToConnectionIdLookup.AddOrUpdate(deviceId, cached, (k, v) => cached);
            return true;
        }

        // Fallback: match by ID, DeviceName, or SerialNumber across connected devices
        var match = _connectionIdToDeviceLookup.Values.FirstOrDefault(d =>
            (d.ID != null && d.ID.Equals(deviceId, StringComparison.OrdinalIgnoreCase)) ||
            (d.DeviceName != null && d.DeviceName.Equals(deviceId, StringComparison.OrdinalIgnoreCase)) ||
            (d.SerialNumber != null && d.SerialNumber.Equals(deviceId, StringComparison.OrdinalIgnoreCase))
        );

        if (match != null && match.ID != null && _deviceIdToConnectionIdLookup.TryGetValue(match.ID, out serviceConnectionId))
        {
            return true;
        }

        serviceConnectionId = null;
        return false;
    }

    public bool TryRemoveByConnectionId(string connectionId, [NotNullWhen(true)] out Device? device)
    {
        if (_connectionIdToDeviceLookup.TryRemove(connectionId, out var lookupResult))
        {
            device = lookupResult;
            _ = _deviceIdToConnectionIdLookup.TryRemove(lookupResult.ID, out _);

            // Remove from the distributed cache too.
            _ = Task.Run(async () =>
            {
                try
                {
                    await _distributedCache.RemoveAsync(ConnectionKey(lookupResult.ID));
                    await _distributedCache.RemoveAsync(DeviceKey(connectionId));
                }
                catch
                {
                    // TTL will expire the entry naturally.
                }
            });

            return true;
        }

        device = null;
        return false;
    }
}
