using System.Security.Cryptography;
using System.Text;

namespace Zepwire.Relay;

/// <summary>
/// Validates session tokens minted by the core server. Token format:
/// <c>{sessionId}.{expiryUnixSeconds}.{role}.{hmacBase64Url}</c> where the
/// HMAC-SHA256 covers <c>{sessionId}.{expiryUnixSeconds}.{role}</c> under
/// the shared relay secret. The relay needs no database access to verify.
/// </summary>
public sealed class RelayTokenValidator
{
    private readonly byte[] _secret;

    public RelayTokenValidator(string sharedSecret)
    {
        _secret = Encoding.UTF8.GetBytes(sharedSecret);
    }

    public bool TryValidate(string? token, out string sessionId, out string role)
    {
        sessionId = string.Empty;
        role = string.Empty;

        if (string.IsNullOrWhiteSpace(token))
        {
            return false;
        }

        var parts = token.Split('.');
        if (parts.Length != 4)
        {
            return false;
        }

        var payload = $"{parts[0]}.{parts[1]}.{parts[2]}";
        var expected = Base64UrlEncode(Hmac(payload));
        if (!CryptographicOperations.FixedTimeEquals(
                Encoding.UTF8.GetBytes(expected),
                Encoding.UTF8.GetBytes(parts[3])))
        {
            return false;
        }

        if (!long.TryParse(parts[1], out var expiryUnixSeconds))
        {
            return false;
        }

        if (DateTimeOffset.UtcNow.ToUnixTimeSeconds() > expiryUnixSeconds)
        {
            return false;
        }

        if (parts[2] is not ("desktop" or "viewer"))
        {
            return false;
        }

        sessionId = parts[0];
        role = parts[2];
        return true;
    }

    private byte[] Hmac(string payload)
    {
        using var hmac = new HMACSHA256(_secret);
        return hmac.ComputeHash(Encoding.UTF8.GetBytes(payload));
    }

    private static string Base64UrlEncode(byte[] bytes)
        => Convert.ToBase64String(bytes).TrimEnd('=').Replace('+', '-').Replace('/', '_');
}
