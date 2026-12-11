using System.Security.Cryptography;
using System.Text;
using Microsoft.AspNetCore.DataProtection;
using Zepwire.Server.Data;
using Zepwire.Shared.Entities;

namespace Zepwire.Server.Services;

public interface ISecretProtectionService
{
    string? Protect(string? plaintext);
    string? Unprotect(string? protectedOrLegacyValue);
    string SignToken(string payload);
    bool TryVerifySignedToken(string? token, out string? payload, TimeSpan? maxAge = null);
    string? VerifySignedToken(string? token, TimeSpan? maxAge = null);
    byte[] DeriveSubkey(string context);
}

public sealed class SecretProtectionService : ISecretProtectionService
{
    public const string EncPrefix = "enc:v1:";
    public const string DpPrefix = "dp:v1:";

    private static readonly Guid MasterSecretDbKey = Guid.Parse("d8e1a942-5c73-4b8e-9a12-3f6c8d9e0a11");
    private const int NonceSize = 12;
    private const int TagSize = 16;

    private readonly IDataProtector _protector;
    private readonly IDataProtector _masterKeyProtector;
    private readonly IAppDbFactory? _appDbFactory;
    private readonly ILogger<SecretProtectionService>? _logger;
    private readonly object _keyLock = new();
    private byte[]? _cachedMasterKey;

    public SecretProtectionService(
        IDataProtectionProvider dataProtectionProvider,
        IAppDbFactory? appDbFactory = null,
        ILogger<SecretProtectionService>? logger = null)
    {
        ArgumentNullException.ThrowIfNull(dataProtectionProvider);
        _protector = dataProtectionProvider.CreateProtector("Zepwire.SecretProtection.Field.v1");
        _masterKeyProtector = dataProtectionProvider.CreateProtector("Zepwire.SecretProtection.MasterKey.v1");
        _appDbFactory = appDbFactory;
        _logger = logger;
    }

    private static readonly Lazy<SecretProtectionService> _fallbackInstance = new(() =>
    {
        var dp = DataProtectionProvider.Create("Zepwire");
        return new SecretProtectionService(dp);
    });

    public static ISecretProtectionService Fallback => _fallbackInstance.Value;

    public string? Protect(string? plaintext)
    {
        if (string.IsNullOrEmpty(plaintext))
        {
            return plaintext;
        }

        if (plaintext.StartsWith(EncPrefix, StringComparison.Ordinal) ||
            plaintext.StartsWith(DpPrefix, StringComparison.Ordinal))
        {
            return plaintext;
        }

        var key = DeriveSubkey("zepwire:aes-gcm:field:v1");
        var nonce = RandomNumberGenerator.GetBytes(NonceSize);
        var plainBytes = Encoding.UTF8.GetBytes(plaintext);
        var cipherBytes = new byte[plainBytes.Length];
        var tag = new byte[TagSize];

        using (var aesGcm = new AesGcm(key, TagSize))
        {
            aesGcm.Encrypt(nonce, plainBytes, cipherBytes, tag);
        }

        var combined = new byte[NonceSize + TagSize + cipherBytes.Length];
        Buffer.BlockCopy(nonce, 0, combined, 0, NonceSize);
        Buffer.BlockCopy(tag, 0, combined, NonceSize, TagSize);
        Buffer.BlockCopy(cipherBytes, 0, combined, NonceSize + TagSize, cipherBytes.Length);

        return EncPrefix + Convert.ToBase64String(combined);
    }

    public string? Unprotect(string? protectedOrLegacyValue)
    {
        if (string.IsNullOrEmpty(protectedOrLegacyValue))
        {
            return protectedOrLegacyValue;
        }

        if (protectedOrLegacyValue.StartsWith(EncPrefix, StringComparison.Ordinal))
        {
            try
            {
                var b64 = protectedOrLegacyValue.Substring(EncPrefix.Length);
                var combined = Convert.FromBase64String(b64);
                if (combined.Length < NonceSize + TagSize)
                {
                    return null;
                }

                var nonce = combined.AsSpan(0, NonceSize);
                var tag = combined.AsSpan(NonceSize, TagSize);
                var cipherBytes = combined.AsSpan(NonceSize + TagSize);
                var plainBytes = new byte[cipherBytes.Length];

                var key = DeriveSubkey("zepwire:aes-gcm:field:v1");
                using var aesGcm = new AesGcm(key, TagSize);
                aesGcm.Decrypt(nonce, cipherBytes, tag, plainBytes);
                return Encoding.UTF8.GetString(plainBytes);
            }
            catch (Exception ex)
            {
                _logger?.LogWarning(ex, "Failed to decrypt enc:v1 protected value.");
                return null;
            }
        }

        if (protectedOrLegacyValue.StartsWith(DpPrefix, StringComparison.Ordinal))
        {
            try
            {
                var protectedPayload = protectedOrLegacyValue.Substring(DpPrefix.Length);
                return _protector.Unprotect(protectedPayload);
            }
            catch (Exception ex)
            {
                _logger?.LogWarning(ex, "Failed to unprotect dp:v1 protected value.");
                return null;
            }
        }

        // Graceful backward compatibility for existing legacy plaintext rows
        return protectedOrLegacyValue;
    }

    public string SignToken(string payload)
    {
        ArgumentNullException.ThrowIfNull(payload);
        var issuedAt = DateTimeOffset.UtcNow.ToUnixTimeSeconds();
        var payloadB64 = Base64UrlEncode(Encoding.UTF8.GetBytes(payload));
        var dataToSign = $"{issuedAt}.{payloadB64}";

        var signingKey = DeriveSubkey("zepwire:hmac:token:v1");
        using var hmac = new HMACSHA256(signingKey);
        var sig = hmac.ComputeHash(Encoding.UTF8.GetBytes(dataToSign));
        var sigB64 = Base64UrlEncode(sig);

        return $"{dataToSign}.{sigB64}";
    }

    public string? VerifySignedToken(string? token, TimeSpan? maxAge = null)
    {
        return TryVerifySignedToken(token, out var payload, maxAge) ? payload : null;
    }

    public bool TryVerifySignedToken(string? token, out string? payload, TimeSpan? maxAge = null)
    {
        payload = null;
        if (string.IsNullOrWhiteSpace(token))
        {
            return false;
        }

        var parts = token.Split('.');
        if (parts.Length != 3)
        {
            return false;
        }

        if (!long.TryParse(parts[0], out var issuedAtSeconds))
        {
            return false;
        }

        var dataToSign = $"{parts[0]}.{parts[1]}";
        byte[] providedSig;
        try
        {
            providedSig = Base64UrlDecode(parts[2]);
        }
        catch
        {
            return false;
        }

        var signingKey = DeriveSubkey("zepwire:hmac:token:v1");
        using var hmac = new HMACSHA256(signingKey);
        var expectedSig = hmac.ComputeHash(Encoding.UTF8.GetBytes(dataToSign));

        if (!CryptographicOperations.FixedTimeEquals(expectedSig, providedSig))
        {
            return false;
        }

        if (maxAge.HasValue)
        {
            var issuedAt = DateTimeOffset.FromUnixTimeSeconds(issuedAtSeconds);
            var now = DateTimeOffset.UtcNow;
            if (issuedAt > now.AddMinutes(5) || now - issuedAt > maxAge.Value)
            {
                return false;
            }
        }

        try
        {
            var payloadBytes = Base64UrlDecode(parts[1]);
            payload = Encoding.UTF8.GetString(payloadBytes);
            return true;
        }
        catch
        {
            payload = null;
            return false;
        }
    }

    public byte[] DeriveSubkey(string context)
    {
        var masterKey = GetOrCreateMasterKey();
        using var hmac = new HMACSHA256(masterKey);
        return hmac.ComputeHash(Encoding.UTF8.GetBytes(context ?? string.Empty));
    }

    private byte[] GetOrCreateMasterKey()
    {
        if (_cachedMasterKey is { Length: 32 })
        {
            return _cachedMasterKey;
        }

        lock (_keyLock)
        {
            if (_cachedMasterKey is { Length: 32 })
            {
                return _cachedMasterKey;
            }

            if (_appDbFactory != null)
            {
                try
                {
                    using var db = _appDbFactory.GetContext();
                    var record = db.KeyValueRecords.Find(MasterSecretDbKey);
                    if (record != null && !string.IsNullOrWhiteSpace(record.Value))
                    {
                        var wrappedBytes = Convert.FromBase64String(record.Value);
                        var unwrapped = _masterKeyProtector.Unprotect(wrappedBytes);
                        if (unwrapped.Length == 32)
                        {
                            _cachedMasterKey = unwrapped;
                            return _cachedMasterKey;
                        }
                    }

                    var freshKey = RandomNumberGenerator.GetBytes(32);
                    var protectedBytes = _masterKeyProtector.Protect(freshKey);
                    var encoded = Convert.ToBase64String(protectedBytes);

                    if (record == null)
                    {
                        db.KeyValueRecords.Add(new KeyValueRecord
                        {
                            Key = MasterSecretDbKey,
                            Value = encoded
                        });
                    }
                    else
                    {
                        record.Value = encoded;
                    }

                    try
                    {
                        db.SaveChanges();
                        _cachedMasterKey = freshKey;
                        return _cachedMasterKey;
                    }
                    catch
                    {
                        // Handle concurrent insert across instances
                        using var retryDb = _appDbFactory.GetContext();
                        var existing = retryDb.KeyValueRecords.Find(MasterSecretDbKey);
                        if (existing != null && !string.IsNullOrWhiteSpace(existing.Value))
                        {
                            var unwrapped = _masterKeyProtector.Unprotect(Convert.FromBase64String(existing.Value));
                            if (unwrapped.Length == 32)
                            {
                                _cachedMasterKey = unwrapped;
                                return _cachedMasterKey;
                            }
                        }
                    }
                }
                catch (Exception ex)
                {
                    // F-10: fail closed. A DB-backed instance must never silently
                    // downgrade to a per-process ephemeral key (that would break
                    // every protected secret/token for other instances and after
                    // restarts, without any operator signal).
                    _logger?.LogError(ex, "Failed to load or create the persisted SecretProtection master key; refusing to fall back to an ephemeral key.");
                    throw new InvalidOperationException(
                        "SecretProtection master key could not be loaded or created. Check database and DataProtection key-ring availability.",
                        ex);
                }
            }
            else
            {
                // Only the explicit no-database instance (Fallback / unit tests)
                // may use an ephemeral key, and it must say so loudly.
                _logger?.LogWarning("SecretProtectionService running without a database factory; using an EPHEMERAL master key (secrets will not survive restart or multi-instance use).");
            }

            _cachedMasterKey = RandomNumberGenerator.GetBytes(32);
            return _cachedMasterKey;
        }
    }

    private static string Base64UrlEncode(byte[] bytes)
    {
        return Convert.ToBase64String(bytes)
            .TrimEnd('=')
            .Replace('+', '-')
            .Replace('/', '_');
    }

    private static byte[] Base64UrlDecode(string input)
    {
        var padded = input.Replace('-', '+').Replace('_', '/');
        switch (padded.Length % 4)
        {
            case 2: padded += "=="; break;
            case 3: padded += "="; break;
        }
        return Convert.FromBase64String(padded);
    }
}
