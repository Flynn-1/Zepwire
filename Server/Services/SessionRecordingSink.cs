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

    string GetOrgRecordingsDirectory(string orgId);
}

/// <summary>On-disk format of a session recording file, as classified by
/// <see cref="SessionRecordingSink.ClassifyRecordingFile"/>.</summary>
public enum RecordingFormat
{
    /// <summary>Encrypted v2 file (ZREC_V2 magic); playable via the AES-GCM stream.</summary>
    V2,

    /// <summary>Plain (unencrypted) .webm file; playable via the raw stream path.</summary>
    PlainWebm,

    /// <summary>Legacy v1 (.webm.enc without the v2 magic), unknown, short, or
    /// unreadable file. Not playable: the v1 decryption path was removed.</summary>
    LegacyOrUnknown,
}

public class SessionRecordingSink : ISessionRecordingSink
{
    public const long MaxRecordingBytesPerSession = 536_870_912; // 512 MB cap per session

    private static readonly byte[] V2Magic = Encoding.ASCII.GetBytes("ZREC_V2\0"); // 8 bytes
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
        // Defense in depth: refuse any path that resolves outside the
        // recordings directory, regardless of caller sanitization. The
        // caller supplies <org>/<date>/<file>; after the containment check
        // the path is rebuilt from plain file-name segments.
        var recordingsRoot = Path.GetFullPath(RecordingsDirectory);
        var relativePath = Path.GetRelativePath(recordingsRoot, Path.GetFullPath(fullPath));
        if (relativePath.StartsWith("..", StringComparison.Ordinal))
        {
            throw new InvalidDataException("Recording path is outside the recordings directory.");
        }

        var segments = relativePath.Split(
            new[] { Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar },
            StringSplitOptions.RemoveEmptyEntries);
        if (segments.Length != 3)
        {
            throw new InvalidDataException("Recording path is outside the recordings directory.");
        }

        var resolvedPath = Path.Combine(
            recordingsRoot,
            Path.GetFileName(segments[0]),
            Path.GetFileName(segments[1]),
            Path.GetFileName(segments[2]));

        if (!File.Exists(resolvedPath))
        {
            throw new FileNotFoundException("Recording file not found.", resolvedPath);
        }

        if (resolvedPath.EndsWith(".webm", StringComparison.OrdinalIgnoreCase))
        {
            return new FileStream(resolvedPath, FileMode.Open, FileAccess.Read, FileShare.Read, 65536, FileOptions.Asynchronous);
        }

        var fileStream = new FileStream(resolvedPath, FileMode.Open, FileAccess.Read, FileShare.Read, 65536, FileOptions.Asynchronous);
        try
        {
            var probe = new byte[8];
            int probeRead = ReadExact(fileStream, probe, 0, 8);
            if (probeRead == 8 && probe.AsSpan().SequenceEqual(V2Magic))
            {
                var v2Key = DeriveV2OrgKey(orgId);
                return new AesGcmRecordingReadStream(fileStream, v2Key);
            }

            // Legacy v1 files are NOT decrypted here. Their key was derived
            // from the public organization ID with a fixed salt (no MAC), so
            // anyone with the org ID could decrypt them. The legacy
            // decryption/migration path has been removed entirely.
            fileStream.Dispose();
            throw new InvalidDataException(
                "Legacy (v1) recording format is no longer supported. " +
                "Only v2 (AES-GCM) recordings can be played back.");
        }
        catch
        {
            fileStream.Dispose();
            throw;
        }
    }

    /// <summary>
    /// Classifies a recording file by extension and header, mirroring
    /// <see cref="GetDecryptedStream"/>: plain .webm files are playable raw;
    /// .webm.enc files are playable only with the v2 magic. Everything else
    /// (legacy v1, unknown, short, or unreadable) is
    /// <see cref="RecordingFormat.LegacyOrUnknown"/>. Reads at most 8 bytes.
    /// </summary>
    public static RecordingFormat ClassifyRecordingFile(string fullPath)
    {
        if (fullPath.EndsWith(".webm", StringComparison.OrdinalIgnoreCase))
        {
            return RecordingFormat.PlainWebm;
        }

        try
        {
            using var stream = new FileStream(fullPath, FileMode.Open, FileAccess.Read, FileShare.Read);
            var probe = new byte[8];
            int probeRead = ReadExact(stream, probe, 0, 8);
            if (probeRead == 8 && probe.AsSpan().SequenceEqual(V2Magic))
            {
                return RecordingFormat.V2;
            }
        }
        catch (Exception)
        {
            // Unreadable files classify as legacy/unknown (not playable).
        }

        return RecordingFormat.LegacyOrUnknown;
    }

    private byte[] DeriveV2OrgKey(string orgId)
    {
        return _secretProtection.DeriveSubkey($"zepwire:recording:aes256gcm:v2:{orgId}");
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
