using Zepwire.Shared.Helpers;
using Microsoft.Extensions.Caching.Distributed;
using System.Text.Json;

namespace Zepwire.Server.Services;

public interface IExpiringTokenService
{
    string GetToken(DateTimeOffset expiration);
    Task<string> GetTokenAsync(DateTimeOffset expiration, CancellationToken cancellationToken = default);
    bool TryGetExpiration(string secret, out DateTimeOffset tokenExpiration);
    Task<(bool IsValid, DateTimeOffset Expiration)> TryGetExpirationAsync(string secret, CancellationToken cancellationToken = default);
}

public class ExpiringTokenService : IExpiringTokenService
{
    private readonly IDistributedCache _cache;

    public ExpiringTokenService(IDistributedCache cache)
    {
        _cache = cache;
    }

    public string GetToken(DateTimeOffset expiration)
    {
        return GetTokenAsync(expiration).GetAwaiter().GetResult();
    }

    public async Task<string> GetTokenAsync(DateTimeOffset expiration, CancellationToken cancellationToken = default)
    {
        var secret = RandomGenerator.GenerateString(36);
        await _cache.SetStringAsync(
            TokenCacheKey(secret),
            JsonSerializer.Serialize(expiration),
            new DistributedCacheEntryOptions { AbsoluteExpiration = expiration },
            cancellationToken);
        return secret;
    }

    public bool TryGetExpiration(string secret, out DateTimeOffset tokenExpiration)
    {
        var (isValid, expiration) = TryGetExpirationAsync(secret).GetAwaiter().GetResult();
        tokenExpiration = expiration;
        return isValid;
    }

    public async Task<(bool IsValid, DateTimeOffset Expiration)> TryGetExpirationAsync(string secret, CancellationToken cancellationToken = default)
    {
        if (string.IsNullOrWhiteSpace(secret))
        {
            return (false, default);
        }

        var key = TokenCacheKey(secret);
        var payload = await _cache.GetStringAsync(key, cancellationToken);
        if (payload is null)
        {
            return (false, default);
        }

        DateTimeOffset tokenExpiration;
        try
        {
            tokenExpiration = JsonSerializer.Deserialize<DateTimeOffset>(payload);
        }
        catch (JsonException)
        {
            if (!DateTimeOffset.TryParse(payload.Trim('"'), out tokenExpiration))
            {
                return (false, default);
            }
        }

        if (tokenExpiration > DateTimeOffset.Now)
        {
            return (true, tokenExpiration);
        }

        return (false, default);
    }

    private static string TokenCacheKey(string secret) => $"Zepwire_ExpiringToken:{secret}";
}
