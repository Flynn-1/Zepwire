using Zepwire.Shared.Helpers;
using Microsoft.Extensions.Caching.Distributed;
using System.Text.Json;

namespace Zepwire.Server.Services;

public sealed record ExpiringTokenContext(
    DateTimeOffset Expiration,
    string? OrganizationId = null,
    string? DeviceId = null,
    Guid? SavedScriptId = null);

public interface IExpiringTokenService
{
    string GetToken(DateTimeOffset expiration);
    string GetToken(DateTimeOffset expiration, string? organizationId, string? deviceId = null, Guid? savedScriptId = null);
    Task<string> GetTokenAsync(DateTimeOffset expiration, CancellationToken cancellationToken = default);
    Task<string> GetTokenAsync(DateTimeOffset expiration, string? organizationId, string? deviceId = null, Guid? savedScriptId = null, CancellationToken cancellationToken = default);
    bool TryGetExpiration(string secret, out DateTimeOffset tokenExpiration);
    Task<(bool IsValid, DateTimeOffset Expiration)> TryGetExpirationAsync(string secret, CancellationToken cancellationToken = default);
    Task<(bool IsValid, ExpiringTokenContext? Context)> TryGetContextAsync(string secret, CancellationToken cancellationToken = default);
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

    public string GetToken(DateTimeOffset expiration, string? organizationId, string? deviceId = null, Guid? savedScriptId = null)
    {
        return GetTokenAsync(expiration, organizationId, deviceId, savedScriptId).GetAwaiter().GetResult();
    }

    public Task<string> GetTokenAsync(DateTimeOffset expiration, CancellationToken cancellationToken = default)
    {
        return GetTokenAsync(expiration, organizationId: null, deviceId: null, savedScriptId: null, cancellationToken);
    }

    public async Task<string> GetTokenAsync(
        DateTimeOffset expiration,
        string? organizationId,
        string? deviceId = null,
        Guid? savedScriptId = null,
        CancellationToken cancellationToken = default)
    {
        var secret = RandomGenerator.GenerateString(36);
        var context = new ExpiringTokenContext(expiration, organizationId, deviceId, savedScriptId);
        await _cache.SetStringAsync(
            TokenCacheKey(secret),
            JsonSerializer.Serialize(context),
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
        var (isValid, context) = await TryGetContextAsync(secret, cancellationToken);
        return isValid && context is not null ? (true, context.Expiration) : (false, default);
    }

    public async Task<(bool IsValid, ExpiringTokenContext? Context)> TryGetContextAsync(string secret, CancellationToken cancellationToken = default)
    {
        if (string.IsNullOrWhiteSpace(secret))
        {
            return (false, null);
        }

        var key = TokenCacheKey(secret);
        var payload = await _cache.GetStringAsync(key, cancellationToken);
        if (payload is null)
        {
            return (false, null);
        }

        ExpiringTokenContext? context = null;
        try
        {
            if (payload.TrimStart().StartsWith('{'))
            {
                context = JsonSerializer.Deserialize<ExpiringTokenContext>(payload);
            }
            else
            {
                var exp = JsonSerializer.Deserialize<DateTimeOffset>(payload);
                context = new ExpiringTokenContext(exp);
            }
        }
        catch (JsonException)
        {
            if (DateTimeOffset.TryParse(payload.Trim('"'), out var exp))
            {
                context = new ExpiringTokenContext(exp);
            }
        }

        if (context is not null && context.Expiration > DateTimeOffset.UtcNow)
        {
            return (true, context);
        }

        return (false, null);
    }

    private static string TokenCacheKey(string secret) => $"Zepwire_ExpiringToken:{secret}";
}
