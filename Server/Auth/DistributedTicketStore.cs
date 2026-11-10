using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Authentication.Cookies;
using Microsoft.Extensions.Caching.Distributed;
using Microsoft.Extensions.Logging;
using System;
using System.Threading.Tasks;

namespace Zepwire.Server.Auth;

/// <summary>
/// Production-grade distributed ITicketStore backed by Redis (IDistributedCache).
/// Offloads authentication cookie ticket payload out of browser cookies and into Redis RAM,
/// avoiding DB queries, reducing cookie sizes, and enabling sub-millisecond O(1) TTL eviction.
/// </summary>
public class DistributedTicketStore : ITicketStore
{
    private const string KeyPrefix = "zepwire:session:ticket:";
    private readonly IDistributedCache _cache;
    private readonly ILogger<DistributedTicketStore> _logger;

    public DistributedTicketStore(IDistributedCache cache, ILogger<DistributedTicketStore> logger)
    {
        _cache = cache;
        _logger = logger;
    }

    public async Task<string> StoreAsync(AuthenticationTicket ticket)
    {
        var guid = Guid.NewGuid().ToString("N");
        var key = KeyPrefix + guid;
        await RenewAsync(key, ticket);
        return key;
    }

    public async Task RenewAsync(string key, AuthenticationTicket ticket)
    {
        try
        {
            var serialized = TicketSerializer.Default.Serialize(ticket);
            var options = new DistributedCacheEntryOptions();

            // Calculate expiry with jitter
            var expiresUtc = ticket.Properties.ExpiresUtc;
            if (expiresUtc.HasValue)
            {
                var lifetime = expiresUtc.Value - DateTimeOffset.UtcNow;
                if (lifetime > TimeSpan.Zero)
                {
                    options.SetAbsoluteExpiration(expiresUtc.Value);
                }
            }
            else
            {
                // Default 24-hour lifetime with random +-30 minute jitter per user session
                var jitterMinutes = Random.Shared.Next(-30, 30);
                options.SetSlidingExpiration(TimeSpan.FromHours(24) + TimeSpan.FromMinutes(jitterMinutes));
            }

            await _cache.SetAsync(key, serialized, options);
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Failed to store/renew session ticket in Redis cache for key {Key}", key);
        }
    }

    public async Task<AuthenticationTicket?> RetrieveAsync(string key)
    {
        try
        {
            var bytes = await _cache.GetAsync(key);
            if (bytes == null || bytes.Length == 0)
            {
                return null;
            }
            return TicketSerializer.Default.Deserialize(bytes);
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Error retrieving session ticket from Redis cache for key {Key}", key);
            return null;
        }
    }

    public async Task RemoveAsync(string key)
    {
        try
        {
            await _cache.RemoveAsync(key);
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Error removing session ticket from Redis cache for key {Key}", key);
        }
    }
}
