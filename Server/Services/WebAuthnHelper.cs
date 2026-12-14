using System;
using System.Formats.Cbor;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using Zepwire.Shared.Models;

namespace Zepwire.Server.Services;

public static class WebAuthnHelper
{
    public static string Base64UrlEncode(byte[] bytes)
    {
        return Convert.ToBase64String(bytes)
            .TrimEnd('=')
            .Replace('+', '-')
            .Replace('/', '_');
    }

    public static byte[] Base64UrlDecode(string input)
    {
        var s = input.Replace('-', '+').Replace('_', '/');
        switch (s.Length % 4)
        {
            case 2: s += "=="; break;
            case 3: s += "="; break;
        }
        return Convert.FromBase64String(s);
    }

    public static (bool Ok, string Error, UserPasskeyCredential? Credential) ParseAndVerifyRegistration(
        string clientDataJsonB64,
        string attestationObjectB64,
        string expectedChallengeB64,
        string expectedRpId,
        string expectedOrigin,
        string deviceName)
    {
        try
        {
            var clientDataBytes = Base64UrlDecode(clientDataJsonB64);
            using var clientDoc = JsonDocument.Parse(clientDataBytes);
            var root = clientDoc.RootElement;
            if (!root.TryGetProperty("type", out var typeProp) || typeProp.GetString() != "webauthn.create")
                return (false, "Invalid WebAuthn clientData type.", null);

            if (!root.TryGetProperty("challenge", out var chalProp) || chalProp.GetString() != expectedChallengeB64)
                return (false, "WebAuthn challenge mismatch.", null);

            if (!root.TryGetProperty("origin", out var originProp) || !OriginMatches(originProp.GetString(), expectedOrigin, expectedRpId))
                return (false, "WebAuthn origin mismatch.", null);

            var attBytes = Base64UrlDecode(attestationObjectB64);
            var reader = new CborReader(attBytes, CborConformanceMode.Lax);
            byte[]? authData = null;
            int? mapLen = reader.ReadStartMap();
            for (int i = 0; mapLen == null || i < mapLen.Value; i++)
            {
                if (reader.PeekState() == CborReaderState.EndMap) break;
                var key = reader.ReadTextString();
                if (key == "authData")
                {
                    authData = reader.ReadByteString();
                }
                else
                {
                    reader.SkipValue();
                }
            }
            reader.ReadEndMap();

            if (authData == null || authData.Length < 55)
                return (false, "Invalid authenticator data.", null);

            var expectedRpHash = SHA256.HashData(Encoding.UTF8.GetBytes(expectedRpId));
            if (!CryptographicOperations.FixedTimeEquals(authData.AsSpan(0, 32), expectedRpHash))
                return (false, "WebAuthn RP ID hash mismatch.", null);

            byte flags = authData[32];
            if ((flags & 0x01) == 0)
                return (false, "User presence flag not set.", null);
            if ((flags & 0x40) == 0)
                return (false, "Attested credential data missing.", null);

            uint signCount = (uint)((authData[33] << 24) | (authData[34] << 16) | (authData[35] << 8) | authData[36]);
            int credIdLen = (authData[53] << 8) | authData[54];
            if (authData.Length < 55 + credIdLen)
                return (false, "Truncated credential ID.", null);

            var credIdBytes = authData.AsSpan(55, credIdLen).ToArray();
            var coseBytes = authData.AsSpan(55 + credIdLen).ToArray();

            var (alg, spkiBase64, parseErr) = ExtractSpkiFromCose(coseBytes);
            if (spkiBase64 == null)
                return (false, parseErr ?? "Unsupported passkey algorithm.", null);

            return (true, string.Empty, new UserPasskeyCredential
            {
                CredentialId = Base64UrlEncode(credIdBytes),
                Name = string.IsNullOrWhiteSpace(deviceName) ? "Passkey / Security Key" : deviceName.Trim(),
                Algorithm = alg,
                PublicKeyBase64 = spkiBase64,
                SignCount = signCount,
                CreatedAt = DateTimeOffset.UtcNow
            });
        }
        catch (Exception ex)
        {
            return (false, $"Passkey registration verification failed: {ex.Message}", null);
        }
    }

    public static (bool Ok, string Error, uint NewSignCount) VerifyAssertion(
        string clientDataJsonB64,
        string authenticatorDataB64,
        string signatureB64,
        string expectedChallengeB64,
        string expectedRpId,
        string expectedOrigin,
        UserPasskeyCredential cred)
    {
        try
        {
            var clientDataBytes = Base64UrlDecode(clientDataJsonB64);
            using var clientDoc = JsonDocument.Parse(clientDataBytes);
            var root = clientDoc.RootElement;
            if (!root.TryGetProperty("type", out var typeProp) || typeProp.GetString() != "webauthn.get")
                return (false, "Invalid WebAuthn assertion type.", 0);

            if (!root.TryGetProperty("challenge", out var chalProp) || chalProp.GetString() != expectedChallengeB64)
                return (false, "WebAuthn challenge mismatch.", 0);

            if (!root.TryGetProperty("origin", out var originProp) || !OriginMatches(originProp.GetString(), expectedOrigin, expectedRpId))
                return (false, "WebAuthn origin mismatch.", 0);

            var authData = Base64UrlDecode(authenticatorDataB64);
            if (authData.Length < 37)
                return (false, "Invalid authenticatorData.", 0);

            var expectedRpHash = SHA256.HashData(Encoding.UTF8.GetBytes(expectedRpId));
            if (!CryptographicOperations.FixedTimeEquals(authData.AsSpan(0, 32), expectedRpHash))
                return (false, "WebAuthn RP ID hash mismatch.", 0);

            if ((authData[32] & 0x01) == 0)
                return (false, "User presence not verified.", 0);

            uint newSignCount = (uint)((authData[33] << 24) | (authData[34] << 16) | (authData[35] << 8) | authData[36]);
            if (cred.SignCount > 0 && newSignCount > 0 && newSignCount <= cred.SignCount)
                return (false, "Passkey signature counter anomaly detected.", 0);

            var clientDataHash = SHA256.HashData(clientDataBytes);
            var signedData = new byte[authData.Length + clientDataHash.Length];
            Buffer.BlockCopy(authData, 0, signedData, 0, authData.Length);
            Buffer.BlockCopy(clientDataHash, 0, signedData, authData.Length, clientDataHash.Length);

            var sigBytes = Base64UrlDecode(signatureB64);
            var spkiBytes = Convert.FromBase64String(cred.PublicKeyBase64);

            bool valid;
            if (cred.Algorithm == -7) // ES256 (ECDSA P-256 SHA-256)
            {
                using var ecdsa = ECDsa.Create();
                ecdsa.ImportSubjectPublicKeyInfo(spkiBytes, out _);
                valid = ecdsa.VerifyData(signedData, sigBytes, HashAlgorithmName.SHA256, DSASignatureFormat.Rfc3279DerSequence);
            }
            else if (cred.Algorithm == -257) // RS256 (RSASSA-PKCS1-v1_5 SHA-256)
            {
                using var rsa = RSA.Create();
                rsa.ImportSubjectPublicKeyInfo(spkiBytes, out _);
                valid = rsa.VerifyData(signedData, sigBytes, HashAlgorithmName.SHA256, RSASignaturePadding.Pkcs1);
            }
            else
            {
                return (false, "Unsupported passkey algorithm.", 0);
            }

            return valid ? (true, string.Empty, newSignCount) : (false, "Passkey signature verification failed.", 0);
        }
        catch (Exception ex)
        {
            return (false, $"Passkey verification error: {ex.Message}", 0);
        }
    }

    private static bool OriginMatches(string? actualOrigin, string expectedOrigin, string expectedRpId)
    {
        if (string.IsNullOrWhiteSpace(actualOrigin)) return false;
        if (string.Equals(actualOrigin.TrimEnd('/'), expectedOrigin.TrimEnd('/'), StringComparison.OrdinalIgnoreCase))
            return true;
        if (Uri.TryCreate(actualOrigin, UriKind.Absolute, out var uri))
        {
            return string.Equals(uri.Host, expectedRpId, StringComparison.OrdinalIgnoreCase);
        }
        return false;
    }

    private static (int Alg, string? SpkiBase64, string? Error) ExtractSpkiFromCose(byte[] coseBytes)
    {
        var reader = new CborReader(coseBytes, CborConformanceMode.Lax);
        int kty = 0;
        int alg = 0;
        int crv = 0;
        byte[]? x = null;
        byte[]? y = null;
        byte[]? n = null;
        byte[]? e = null;

        int? mapLen = reader.ReadStartMap();
        for (int i = 0; mapLen == null || i < mapLen.Value; i++)
        {
            if (reader.PeekState() == CborReaderState.EndMap) break;
            int label = reader.ReadInt32();
            switch (label)
            {
                case 1: kty = reader.ReadInt32(); break;
                case 3: alg = reader.ReadInt32(); break;
                case -1:
                    if (kty == 2) crv = reader.ReadInt32();
                    else if (kty == 3) n = reader.ReadByteString();
                    else reader.SkipValue();
                    break;
                case -2:
                    if (kty == 2) x = reader.ReadByteString();
                    else if (kty == 3) e = reader.ReadByteString();
                    else reader.SkipValue();
                    break;
                case -3:
                    if (kty == 2) y = reader.ReadByteString();
                    else reader.SkipValue();
                    break;
                default:
                    reader.SkipValue();
                    break;
            }
        }
        reader.ReadEndMap();

        if (kty == 2 && (alg == -7 || alg == 0) && crv == 1 && x != null && y != null)
        {
            using var ecdsa = ECDsa.Create(new ECParameters
            {
                Curve = ECCurve.NamedCurves.nistP256,
                Q = new ECPoint { X = x, Y = y }
            });
            return (-7, Convert.ToBase64String(ecdsa.ExportSubjectPublicKeyInfo()), null);
        }

        if (kty == 3 && (alg == -257 || alg == 0) && n != null && e != null)
        {
            using var rsa = RSA.Create(new RSAParameters { Modulus = n, Exponent = e });
            return (-257, Convert.ToBase64String(rsa.ExportSubjectPublicKeyInfo()), null);
        }

        return (alg, null, $"Unsupported COSE key type (kty={kty}, alg={alg}). Only ES256 and RS256 are supported.");
    }
}
