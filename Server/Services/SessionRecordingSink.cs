using System.Buffers.Binary;
using System.IO;
using System.Security.Cryptography;
using System.Text;
using System.Text.RegularExpressions;
using Zepwire.Server.Models;

namespace Zepwire.Server.Services;

/// <summary>
/// Service responsible for securely encrypting, storing, and decrypting remote control session recordings.
/// </summary>
public interface ISessionRecordingSink
{
    Task SinkWebmStream(
        IAsyncEnumerable<byte[]> webmStream,
        RemoteControlSession session);

    Stream GetDecryptedStream(string fullPath, string orgId);

    /// <summary>
    /// F-11: re-encrypts a legacy v1 (AES-CBC, publicly-derivable key) recording
    /// into v2 AES-GCM format in place. Returns true when a migration happened,
    /// false when the file was already v2.
    /// </summary>
    Task<bool> MigrateLegacyRecordingAsync(string fullPath, string orgId);

    string GetOrgRecordingsDirectory(string orgId);
}

public class SessionRecordingSink : ISessionRecordingSink
{
    public const long MaxRecordingBytesPerSession = 536_870_912; // 512 MB cap per session

    private static readonly byte[] V2Magic = Encoding.ASCII.GetBytes("ZREC_V2\0"); // 8 bytes
    private static readonly byte[] LegacyMasterSalt = Encoding.UTF8.GetBytes("Zepwire-Recording-Encryption-Master-Salt-v1");
    private const int MaxFramePlainBytes = 262_144; // 256 KB per GCM frame
    private const int NonceSize = 12;
    private const int TagSize = 16;

    private readonly ILogger<SessionRecordingSink> _logger;
    private readonly ISecretProtectionService _secretProtection;

    public SessionRecordingSink(
        ILogger<SessionRecordingSink> logger,
        ISecretProtectionService? secretProtection = null)
    {
        _logger = logger;
        _secretProtection = secretProtection ?? SecretProtectionService.Fallback;
    }

    public static string RecordingsDirectory =>
        Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "AppData", "recordings");

    public string GetOrgRecordingsDirectory(string orgId)
    {
        var safeOrg = SanitizeFileName(!string.IsNullOrWhiteSpace(orgId) ? orgId : "default");
        return Path.Combine(RecordingsDirectory, safeOrg);
    }

    public async Task SinkWebmStream(IAsyncEnumerable<byte[]> webmStream, RemoteControlSession session)
    {
        try
        {
            var orgId = !string.IsNullOrWhiteSpace(session.OrganizationId) ? session.OrganizationId : "default";
            var orgDir = GetOrgRecordingsDirectory(orgId);
            var dateFolder = $"{DateTime.Now:yyyy-MM-dd}";
            var targetDir = Path.Combine(orgDir, dateFolder);
            _ = Directory.CreateDirectory(targetDir);

            var timeStamp = DateTime.Now.ToString("yyyy-MM-dd_HH-mm-ss");
            var deviceIdentifier = !string.IsNullOrWhiteSpace(session.MachineName)
                ? session.MachineName
                : (!string.IsNullOrWhiteSpace(session.SerialNumber) ? session.SerialNumber : (!string.IsNullOrWhiteSpace(session.DeviceId) ? session.DeviceId : "UnknownDevice"));

            var technician = !string.IsNullOrWhiteSpace(session.RequesterUserName)
                ? session.RequesterUserName
                : (!string.IsNullOrWhiteSpace(session.RequesterName) ? session.RequesterName : "Technician");

            var safeDevice = SanitizeFileName(deviceIdentifier);
            var safeTechnician = SanitizeFileName(technician);
            var fileName = $"{timeStamp}_{safeDevice}_{safeTechnician}.webm.enc";
            var filePath = Path.Combine(targetDir, fileName);

            var key = DeriveV2OrgKey(orgId);
            long totalPlainBytes = 0;

            await using var fileStream = new FileStream(filePath, FileMode.Create, FileAccess.Write, FileShare.None, 65536, useAsync: true);
            await fileStream.WriteAsync(V2Magic);

            using var aesGcm = new AesGcm(key, TagSize);
            var headerBuf = new byte[4 + NonceSize + TagSize];

            await foreach (var chunk in webmStream)
            {
                if (chunk == null || chunk.Length == 0)
                {
                    continue;
                }

                if (totalPlainBytes + chunk.Length > MaxRecordingBytesPerSession)
                {
                    _logger.LogWarning(
                        "Session recording exceeded {MaxBytes} bytes cap for session {SessionId}; truncating stream.",
                        MaxRecordingBytesPerSession,
                        session.UnattendedSessionId);
                    break;
                }

                int offset = 0;
                while (offset < chunk.Length)
                {
                    int sliceLen = Math.Min(MaxFramePlainBytes, chunk.Length - offset);
                    var cipherBuf = new byte[sliceLen];
                    EncryptGcmFrame(aesGcm, chunk, offset, sliceLen, headerBuf, cipherBuf);

                    await fileStream.WriteAsync(headerBuf);
                    await fileStream.WriteAsync(cipherBuf);

                    offset += sliceLen;
                    totalPlainBytes += sliceLen;
                }
            }

            // Write 4-byte zero-length sentinel marking clean EOF
            var eof = new byte[4];
            await fileStream.WriteAsync(eof);
            await fileStream.FlushAsync();

            _logger.LogInformation("Successfully saved encrypted v2 session recording: {fileName} for org {orgId}", fileName, orgId);
        }
        catch (OperationCanceledException)
        {
            _logger.LogInformation("Session recording stream ended for session {sessionId}.", session?.UnattendedSessionId);
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Error while sinking and encrypting webm stream for session {sessionId}.", session?.UnattendedSessionId);
        }
    }

    private static void EncryptGcmFrame(
        AesGcm aesGcm,
        byte[] sourceChunk,
        int offset,
        int sliceLen,
        byte[] headerBuf,
        byte[] cipherBuf)
    {
        var plainSlice = sourceChunk.AsSpan(offset, sliceLen);
        BinaryPrimitives.WriteInt32LittleEndian(headerBuf.AsSpan(0, 4), sliceLen);
        var nonceSpan = headerBuf.AsSpan(4, NonceSize);
        var tagSpan = headerBuf.AsSpan(4 + NonceSize, TagSize);
        RandomNumberGenerator.Fill(nonceSpan);
        aesGcm.Encrypt(nonceSpan, plainSlice, cipherBuf, tagSpan);
    }

    public Stream GetDecryptedStream(string fullPath, string orgId)
    {
        if (!File.Exists(fullPath))
        {
            throw new FileNotFoundException("Recording file not found.", fullPath);
        }

        if (fullPath.EndsWith(".webm", StringComparison.OrdinalIgnoreCase))
        {
            return new FileStream(fullPath, FileMode.Open, FileAccess.Read, FileShare.Read, 65536, FileOptions.Asynchronous);
        }

        var fileStream = new FileStream(fullPath, FileMode.Open, FileAccess.Read, FileShare.Read, 65536, FileOptions.Asynchronous);
        try
        {
            var probe = new byte[8];
            int probeRead = ReadExact(fileStream, probe, 0, 8);
            if (probeRead == 8 && probe.AsSpan().SequenceEqual(V2Magic))
            {
                var v2Key = DeriveV2OrgKey(orgId);
                return new AesGcmRecordingReadStream(fileStream, v2Key);
            }

            // F-11: legacy v1 files are NOT decrypted here. Their key is derived
            // from the public organization ID with a fixed salt, so anyone with
            // the org ID can decrypt them. Run MigrateLegacyRecordingAsync to
            // re-encrypt them into v2 (master-secret-derived) format first.
            fileStream.Dispose();
            throw new InvalidDataException(
                "Legacy (v1) recording format is no longer decryptable in place. " +
                "Re-encrypt it with MigrateLegacyRecordingAsync (F-11).");
        }
        catch
        {
            fileStream.Dispose();
            throw;
        }
    }

    private byte[] DeriveV2OrgKey(string orgId)
    {
        return _secretProtection.DeriveSubkey($"zepwire:recording:aes256gcm:v2:{orgId}");
    }

    private static byte[] DeriveLegacyOrgKey(string orgId)
    {
        var rawKeyBytes = Encoding.UTF8.GetBytes($"Zepwire-Org-Recording-AES256-Secret-{orgId}");
        using var hmac = new HMACSHA256(LegacyMasterSalt);
        return hmac.ComputeHash(rawKeyBytes);
    }

    /// <summary>
    /// F-11: migrates a legacy v1 recording (AES-256-CBC under a key derivable
    /// from the public org ID) to v2 AES-GCM framing (key derived from the
    /// server master secret). Streams through a temp file in the same
    /// directory and atomically replaces the original. Returns false when the
    /// file is already v2.
    /// </summary>
    public async Task<bool> MigrateLegacyRecordingAsync(string fullPath, string orgId)
    {
        if (!File.Exists(fullPath))
        {
            throw new FileNotFoundException("Recording file not found.", fullPath);
        }

        if (fullPath.EndsWith(".webm", StringComparison.OrdinalIgnoreCase))
        {
            throw new InvalidDataException("Plain .webm recordings need no migration and are not encrypted recordings.");
        }

        string tempPath = fullPath + $".migrating-{Guid.NewGuid():N}.tmp";
        try
        {
            // Probe for v2 magic.
            await using (var probeStream = new FileStream(fullPath, FileMode.Open, FileAccess.Read, FileShare.Read, 65536, useAsync: true))
            {
                var probe = new byte[8];
                int probeRead = await ReadExactAsync(probeStream, probe);
                if (probeRead == 8 && probe.AsSpan().SequenceEqual(V2Magic))
                {
                    return false;
                }
            }

            var v2Key = DeriveV2OrgKey(orgId);
            var legacyKey = DeriveLegacyOrgKey(orgId);

            // Inner scope: source/dest streams must be closed before the
            // atomic replace (Windows refuses to overwrite an open file).
            {
                await using var source = new FileStream(fullPath, FileMode.Open, FileAccess.Read, FileShare.Read, 65536, useAsync: true);
                var iv = new byte[16];
                if (await ReadExactAsync(source, iv) < 16)
                {
                    throw new InvalidDataException("Invalid legacy recording header.");
                }

                using var legacyAes = Aes.Create();
                legacyAes.Key = legacyKey;
                legacyAes.IV = iv;
                legacyAes.Mode = CipherMode.CBC;
                legacyAes.Padding = PaddingMode.PKCS7;

                await using var legacyPlain = new CryptoStream(source, legacyAes.CreateDecryptor(), CryptoStreamMode.Read);

                await using var dest = new FileStream(tempPath, FileMode.CreateNew, FileAccess.Write, FileShare.None, 65536, useAsync: true);
                await dest.WriteAsync(V2Magic);

                using var aesGcm = new AesGcm(v2Key, TagSize);
                var headerBuf = new byte[4 + NonceSize + TagSize];
                var plainBuf = new byte[MaxFramePlainBytes];
                int read;
                while ((read = await ReadSomeAsync(legacyPlain, plainBuf)) > 0)
                {
                    var cipherBuf = new byte[read];
                    EncryptGcmFrame(aesGcm, plainBuf, 0, read, headerBuf, cipherBuf);
                    await dest.WriteAsync(headerBuf);
                    await dest.WriteAsync(cipherBuf);
                }

                await dest.WriteAsync(new byte[4]);
                await dest.FlushAsync();
            }

            File.Move(tempPath, fullPath, overwrite: true);
            _logger.LogInformation("Migrated legacy recording {File} to v2 format (F-11).", Path.GetFileName(fullPath));
            return true;
        }
        catch
        {
            try { if (File.Exists(tempPath)) File.Delete(tempPath); } catch { }
            throw;
        }
    }

    private static async Task<int> ReadExactAsync(Stream stream, byte[] buffer)
    {
        int total = 0;
        while (total < buffer.Length)
        {
            int n = await stream.ReadAsync(buffer.AsMemory(total, buffer.Length - total));
            if (n <= 0) break;
            total += n;
        }
        return total;
    }

    private static async Task<int> ReadSomeAsync(Stream stream, byte[] buffer)
    {
        // Fill as much as possible up to one frame for stable framing.
        int total = 0;
        while (total < buffer.Length)
        {
            int n = await stream.ReadAsync(buffer.AsMemory(total, buffer.Length - total));
            if (n <= 0) break;
            total += n;
        }
        return total;
    }

    private static int ReadExact(Stream stream, byte[] buffer, int offset, int count)
    {
        int total = 0;
        while (total < count)
        {
            int n = stream.Read(buffer, offset + total, count - total);
            if (n <= 0) break;
            total += n;
        }
        return total;
    }

    private static string SanitizeFileName(string input)
    {
        if (string.IsNullOrWhiteSpace(input)) return "Unknown";
        var invalid = new string(Path.GetInvalidFileNameChars()) + new string(Path.GetInvalidPathChars());
        var sanitized = Regex.Replace(input, "[" + Regex.Escape(invalid) + "]", "_");
        return sanitized.Trim();
    }

    private sealed class AesGcmRecordingReadStream : Stream
    {
        private readonly Stream _inner;
        private readonly byte[] _key;
        private byte[] _currentPlain = Array.Empty<byte>();
        private int _currentOffset;
        private int _currentLength;
        private bool _eof;
        private bool _disposed;

        public AesGcmRecordingReadStream(Stream inner, byte[] key)
        {
            _inner = inner;
            _key = key;
        }

        public override bool CanRead => !_disposed;
        public override bool CanSeek => false;
        public override bool CanWrite => false;
        public override long Length => throw new NotSupportedException();
        public override long Position
        {
            get => throw new NotSupportedException();
            set => throw new NotSupportedException();
        }

        public override int Read(byte[] buffer, int offset, int count)
        {
            return ReadAsync(buffer.AsMemory(offset, count), CancellationToken.None).GetAwaiter().GetResult();
        }

        public override async ValueTask<int> ReadAsync(Memory<byte> buffer, CancellationToken cancellationToken = default)
        {
            if (buffer.Length == 0 || _eof)
            {
                return 0;
            }

            if (_currentOffset >= _currentLength)
            {
                var loaded = await LoadNextChunkAsync(cancellationToken);
                if (!loaded)
                {
                    _eof = true;
                    return 0;
                }
            }

            int toCopy = Math.Min(buffer.Length, _currentLength - _currentOffset);
            _currentPlain.AsMemory(_currentOffset, toCopy).CopyTo(buffer);
            _currentOffset += toCopy;
            return toCopy;
        }

        private async Task<bool> LoadNextChunkAsync(CancellationToken ct)
        {
            var lenBuf = new byte[4];
            int r = await ReadExactAsync(_inner, lenBuf, ct);
            if (r == 0)
            {
                return false;
            }
            if (r < 4)
            {
                throw new InvalidDataException("Truncated recording frame header.");
            }

            int plainLen = BinaryPrimitives.ReadInt32LittleEndian(lenBuf);
            if (plainLen == 0)
            {
                return false;
            }
            if (plainLen < 0 || plainLen > MaxFramePlainBytes * 4)
            {
                throw new InvalidDataException("Invalid recording frame size.");
            }

            var meta = new byte[NonceSize + TagSize];
            if (await ReadExactAsync(_inner, meta, ct) < meta.Length)
            {
                throw new InvalidDataException("Truncated recording frame metadata.");
            }

            var cipher = new byte[plainLen];
            if (await ReadExactAsync(_inner, cipher, ct) < plainLen)
            {
                throw new InvalidDataException("Truncated recording ciphertext.");
            }

            if (_currentPlain.Length < plainLen)
            {
                _currentPlain = new byte[plainLen];
            }

            using var aesGcm = new AesGcm(_key, TagSize);
            aesGcm.Decrypt(
                meta.AsSpan(0, NonceSize),
                cipher,
                meta.AsSpan(NonceSize, TagSize),
                _currentPlain.AsSpan(0, plainLen));

            _currentOffset = 0;
            _currentLength = plainLen;
            return true;
        }

        private static async Task<int> ReadExactAsync(Stream stream, byte[] buffer, CancellationToken ct)
        {
            int total = 0;
            while (total < buffer.Length)
            {
                int n = await stream.ReadAsync(buffer.AsMemory(total, buffer.Length - total), ct);
                if (n <= 0) break;
                total += n;
            }
            return total;
        }

        public override void Flush() { }
        public override long Seek(long offset, SeekOrigin origin) => throw new NotSupportedException();
        public override void SetLength(long value) => throw new NotSupportedException();
        public override void Write(byte[] buffer, int offset, int count) => throw new NotSupportedException();

        protected override void Dispose(bool disposing)
        {
            if (!_disposed)
            {
                if (disposing)
                {
                    _inner.Dispose();
                    CryptographicOperations.ZeroMemory(_key);
                }
                _disposed = true;
            }
            base.Dispose(disposing);
        }
    }
}
