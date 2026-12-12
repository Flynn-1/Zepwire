using System.Security.Cryptography;
using System.Text;

namespace Zepwire.Server.Services.Relay;

/// <summary>
/// Mints single-pairing session tokens for media relays. Format:
/// <c>{sessionId}.{expiryUnixSeconds}.{role}.{hmacBase64Url}</c> — the relay
/// verifies signature and expiry with the shared secret, no DB lookup.
/// </summary>
public interface IRelayTokenMinter
{
    bool IsEnabled { get; }
    string Mint(string sessionId, string role, TimeSpan ttl);
}

public sealed class RelayTokenMinter : IRelayTokenMinter
{
    private readonly byte[]? _secret;

    public RelayTokenMinter(IConfiguration configuration)
    {
        var secret = configuration["Relay:SharedSecret"];
        _secret = string.IsNullOrWhiteSpace(secret) ? null : Encoding.UTF8.GetBytes(secret);
    }

    public bool IsEnabled => _secret is not null;

    public string Mint(string sessionId, string role, TimeSpan ttl)
    {
        if (_secret is null)
        {
            throw new InvalidOperationException("Relay token minting requires Relay:SharedSecret to be configured.");
        }

        var expiry = DateTimeOffset.UtcNow.Add(ttl).ToUnixTimeSeconds();
        var payload = $"{sessionId}.{expiry}.{role}";
        using var hmac = new HMACSHA256(_secret);
        var signature = Convert.ToBase64String(hmac.ComputeHash(Encoding.UTF8.GetBytes(payload)))
            .TrimEnd('=').Replace('+', '-').Replace('/', '_');
        return $"{payload}.{signature}";
    }
}
