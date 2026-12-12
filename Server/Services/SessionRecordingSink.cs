using System.Buffers.Binary;
using System.IO;
using System.Security.Cryptography;
using System.Text;
using System.Text.RegularExpressions;
using Zepwire.Server.Models;
using Zepwire.Server.Services.Storage;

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

    Task<Stream> GetDecryptedStreamAsync(string orgId, string dateFolder, string fileName, string? keyOrgId = null, CancellationToken cancellationToken = default);

    Task<RecordingFormat> ClassifyRecordingAsync(string key, CancellationToken cancellationToken = default);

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
    private readonly IObjectStorage _storage;

    public SessionRecordingSink(
        ILogger<SessionRecordingSink> logger,
        ISecretProtectionService? secretProtection = null,
        IObjectStorage? storage = null)
    {
        _logger = logger;
        _secretProtection = secretProtection ?? SecretProtectionService.Fallback;
        _storage = storage ?? new LocalObjectStorage(Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "AppData"));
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
        string? tempPath = null;
        try
        {
            var orgId = !string.IsNullOrWhiteSpace(session.OrganizationId) ? session.OrganizationId : "default";
            var dateFolder = $"{DateTime.Now:yyyy-MM-dd}";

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
            var objectKey = $"recordings/{SanitizeFileName(orgId)}/{dateFolder}/{fileName}";

            // Spool encrypted frames to a temp file, then hand off to the
            // configured object storage (local disk or S3-compatible). This
            // keeps memory bounded for long recordings on every backend.
            tempPath = Path.Combine(Path.GetTempPath(), $"zepwire_rec_{Guid.NewGuid():N}.tmp");

            var key = DeriveV2OrgKey(orgId);
            long totalPlainBytes = 0;

            await using var fileStream = new FileStream(tempPath, FileMode.CreateNew, FileAccess.Write, FileShare.None, 65536, useAsync: true);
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
            await fileStream.DisposeAsync();

            await using (var uploadStream = new FileStream(tempPath, FileMode.Open, FileAccess.Read, FileShare.Read, 65536, useAsync: true))
            {
                await _storage.PutAsync(objectKey, uploadStream, "application/octet-stream");
            }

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
        finally
        {
            if (tempPath is not null)
            {
                try { File.Delete(tempPath); } catch { /* best effort */ }
            }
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

        var pathOrg = Path.GetFileName(segments[0]);
        var dateFolder = Path.GetFileName(segments[1]);
        var fileName = Path.GetFileName(segments[2]);
        return GetDecryptedStreamAsync(pathOrg, dateFolder, fileName, orgId).GetAwaiter().GetResult();
    }

    /// <summary>
    /// Opens a recording from the configured object storage and returns its
    /// decrypted (v2) or raw (plain .webm) stream. Segments are rebuilt from
    /// plain file names so traversal input can never escape the org prefix.
    /// <paramref name="keyOrgId"/> selects the decryption key when it differs
    /// from the storage org (path-based callers); defaults to <paramref name="orgId"/>.
    /// </summary>
    public async Task<Stream> GetDecryptedStreamAsync(string orgId, string dateFolder, string fileName, string? keyOrgId = null, CancellationToken cancellationToken = default)
    {
        var safeOrg = SanitizeFileName(!string.IsNullOrWhiteSpace(orgId) ? orgId : "default");
        var safeDate = Path.GetFileName(dateFolder);
        var safeFile = Path.GetFileName(fileName);
        var key = $"recordings/{safeOrg}/{safeDate}/{safeFile}";

        var stream = await _storage.GetAsync(key, cancellationToken);
        if (stream is null)
        {
            throw new FileNotFoundException("Recording file not found.", key);
        }

        if (safeFile.EndsWith(".webm", StringComparison.OrdinalIgnoreCase))
        {
            return stream;
        }

        try
        {
            var probe = new byte[8];
            int probeRead = ReadExact(stream, probe, 0, 8);
            if (probeRead == 8 && probe.AsSpan().SequenceEqual(V2Magic))
            {
                var v2Key = DeriveV2OrgKey(keyOrgId ?? orgId);
                return new AesGcmRecordingReadStream(stream, v2Key);
            }

            // Legacy v1 files are NOT decrypted here. Their key was derived
            // from the public organization ID with a fixed salt (no MAC), so
            // anyone with the org ID could decrypt them. The legacy
            // decryption/migration path has been removed entirely.
            stream.Dispose();
            throw new InvalidDataException(
                "Legacy (v1) recording format is no longer supported. " +
                "Only v2 (AES-GCM) recordings can be played back.");
        }
        catch
        {
            stream.Dispose();
            throw;
        }
    }

    /// <summary>
    /// Classifies a stored recording by extension and 8-byte header probe,
    /// mirroring <see cref="GetDecryptedStreamAsync"/>. Uses a range read so
    /// large objects are not downloaded just to classify them.
    /// </summary>
    public async Task<RecordingFormat> ClassifyRecordingAsync(string key, CancellationToken cancellationToken = default)
    {
        if (key.EndsWith(".webm", StringComparison.OrdinalIgnoreCase))
        {
            return RecordingFormat.PlainWebm;
        }

        try
        {
            await using var stream = await _storage.GetRangeAsync(key, 0, 8, cancellationToken);
            if (stream is null)
            {
                return RecordingFormat.LegacyOrUnknown;
            }

            var probe = new byte[8];
            int probeRead = ReadExact(stream, probe, 0, 8);
            if (probeRead == 8 && probe.AsSpan().SequenceEqual(V2Magic))
            {
                return RecordingFormat.V2;
            }
        }
        catch (Exception)
        {
            // Unreadable objects classify as legacy/unknown (not playable).
        }

        return RecordingFormat.LegacyOrUnknown;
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
