namespace Zepwire.Server.Services.Storage;

/// <summary>
/// Object storage backed by the local filesystem. Keys map to files under
/// the configured root directory, preserving the historical on-disk layout
/// (for example <c>{root}/recordings/{org}/{date}/{file}</c>).
/// </summary>
public sealed class LocalObjectStorage : IObjectStorage
{
    private readonly string _root;

    public LocalObjectStorage(string rootDirectory)
    {
        _root = Path.GetFullPath(rootDirectory);
        Directory.CreateDirectory(_root);
    }

    private string ResolvePath(string key)
    {
        ObjectKeyValidator.Validate(key);

        // Rebuild the path from sanitized segment names so no part of the
        // key can escape the root, then verify containment of the fully
        // resolved path as defense in depth.
        var segments = key.Split(new[] { '/', '\\' }, StringSplitOptions.RemoveEmptyEntries);
        var fullPath = segments.Length switch
        {
            1 => Path.Combine(_root, Path.GetFileName(segments[0])),
            2 => Path.Combine(_root, Path.GetFileName(segments[0]), Path.GetFileName(segments[1])),
            3 => Path.Combine(_root, Path.GetFileName(segments[0]), Path.GetFileName(segments[1]), Path.GetFileName(segments[2])),
            4 => Path.Combine(_root, Path.GetFileName(segments[0]), Path.GetFileName(segments[1]), Path.GetFileName(segments[2]), Path.GetFileName(segments[3])),
            _ => throw new ArgumentException("Storage key has too many segments.", nameof(key))
        };

        var resolved = Path.GetFullPath(fullPath);
        var rootWithSeparator = _root.EndsWith(Path.DirectorySeparatorChar)
            ? _root
            : _root + Path.DirectorySeparatorChar;
        if (!resolved.StartsWith(rootWithSeparator, StringComparison.OrdinalIgnoreCase))
        {
            throw new ArgumentException("Storage key resolves outside the storage root.", nameof(key));
        }

        return resolved;
    }

    public async Task PutAsync(string key, Stream content, string contentType, CancellationToken cancellationToken = default)
    {
        _ = contentType; // Local filesystem has no content-type metadata.
        var fullPath = ResolvePath(key);
        Directory.CreateDirectory(Path.GetDirectoryName(fullPath)!);

        var tempPath = fullPath + ".tmp-" + Guid.NewGuid().ToString("N");
        try
        {
            await using (var file = new FileStream(tempPath, FileMode.CreateNew, FileAccess.Write, FileShare.None, 65536, useAsync: true))
            {
                await content.CopyToAsync(file, cancellationToken);
                await file.FlushAsync(cancellationToken);
            }

            File.Move(tempPath, fullPath, overwrite: true);
        }
        catch
        {
            try { File.Delete(tempPath); } catch { /* best effort */ }
            throw;
        }
    }

    public Task<Stream?> GetAsync(string key, CancellationToken cancellationToken = default)
    {
        var fullPath = ResolvePath(key);
        if (!File.Exists(fullPath))
        {
            return Task.FromResult<Stream?>(null);
        }

        Stream stream = new FileStream(fullPath, FileMode.Open, FileAccess.Read, FileShare.Read, 65536, FileOptions.Asynchronous);
        return Task.FromResult<Stream?>(stream);
    }

    public Task<Stream?> GetRangeAsync(string key, long offset, int count, CancellationToken cancellationToken = default)
    {
        var fullPath = ResolvePath(key);
        if (!File.Exists(fullPath))
        {
            return Task.FromResult<Stream?>(null);
        }

        Stream stream = new FileStream(fullPath, FileMode.Open, FileAccess.Read, FileShare.Read, 4096, FileOptions.Asynchronous);
        if (stream.CanSeek && offset > 0)
        {
            stream.Seek(offset, SeekOrigin.Begin);
        }

        Stream result = new LimitedReadStream(stream, count);
        return Task.FromResult<Stream?>(result);
    }

    // Bounds reads to a maximum byte count (used for range reads).
    private sealed class LimitedReadStream : Stream
    {
        private readonly Stream _inner;
        private long _remaining;

        public LimitedReadStream(Stream inner, long maxBytes)
        {
            _inner = inner;
            _remaining = maxBytes;
        }

        public override bool CanRead => _inner.CanRead;
        public override bool CanSeek => false;
        public override bool CanWrite => false;
        public override long Length => throw new NotSupportedException();
        public override long Position { get => throw new NotSupportedException(); set => throw new NotSupportedException(); }

        public override int Read(byte[] buffer, int offset, int count)
        {
            if (_remaining <= 0) return 0;
            return _inner.Read(buffer, offset, (int)Math.Min(count, _remaining));
        }

        public override async ValueTask<int> ReadAsync(Memory<byte> buffer, CancellationToken cancellationToken = default)
        {
            if (_remaining <= 0) return 0;
            var slice = buffer.Slice(0, (int)Math.Min(buffer.Length, _remaining));
            var read = await _inner.ReadAsync(slice, cancellationToken);
            _remaining -= read;
            return read;
        }

        public override void Flush() { }
        public override long Seek(long offset, SeekOrigin origin) => throw new NotSupportedException();
        public override void SetLength(long value) => throw new NotSupportedException();
        public override void Write(byte[] buffer, int offset, int count) => throw new NotSupportedException();

        protected override void Dispose(bool disposing)
        {
            if (disposing) _inner.Dispose();
            base.Dispose(disposing);
        }
    }

    public Task<bool> ExistsAsync(string key, CancellationToken cancellationToken = default)
        => Task.FromResult(File.Exists(ResolvePath(key)));

    public Task DeleteAsync(string key, CancellationToken cancellationToken = default)
    {
        var fullPath = ResolvePath(key);
        if (File.Exists(fullPath))
        {
            File.Delete(fullPath);
        }

        return Task.CompletedTask;
    }

    public Task<IReadOnlyList<ObjectInfo>> ListAsync(string prefix, CancellationToken cancellationToken = default)
    {
        ObjectKeyValidator.Validate(prefix);
        var prefixPath = ResolvePath(prefix);
        var results = new List<ObjectInfo>();
        if (!Directory.Exists(prefixPath))
        {
            return Task.FromResult<IReadOnlyList<ObjectInfo>>(results);
        }

        foreach (var file in Directory.GetFiles(prefixPath, "*", SearchOption.AllDirectories))
        {
            cancellationToken.ThrowIfCancellationRequested();
            var info = new FileInfo(file);
            var relative = Path.GetRelativePath(_root, file).Replace(Path.DirectorySeparatorChar, '/');
            results.Add(new ObjectInfo(relative, info.Length, info.LastWriteTimeUtc));
        }

        return Task.FromResult<IReadOnlyList<ObjectInfo>>(results);
    }
}
