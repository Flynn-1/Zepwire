namespace Zepwire.Server.Services.Storage;

/// <summary>Metadata for one stored object.</summary>
public record ObjectInfo(string Key, long Size, DateTimeOffset LastModified);

/// <summary>
/// Key-addressed object storage used for session recordings and database
/// backups. Keys are forward-slash logical paths (for example
/// <c>recordings/{orgId}/{yyyy-MM-dd}/{file}.webm.enc</c>). Implementations
/// must reject keys containing <c>..</c> segments or a leading slash.
/// </summary>
public interface IObjectStorage
{
    /// <summary>Stores <paramref name="content"/> under <paramref name="key"/>. The stream may be non-seekable.</summary>
    Task PutAsync(string key, Stream content, string contentType, CancellationToken cancellationToken = default);

    /// <summary>Opens the object for reading, or returns null when it does not exist. Caller disposes the stream.</summary>
    Task<Stream?> GetAsync(string key, CancellationToken cancellationToken = default);

    /// <summary>
    /// Reads up to <paramref name="count"/> bytes starting at
    /// <paramref name="offset"/> without downloading the whole object.
    /// Returns null when the object does not exist.
    /// </summary>
    Task<Stream?> GetRangeAsync(string key, long offset, int count, CancellationToken cancellationToken = default);

    Task<bool> ExistsAsync(string key, CancellationToken cancellationToken = default);

    Task DeleteAsync(string key, CancellationToken cancellationToken = default);

    /// <summary>Lists objects whose keys start with <paramref name="prefix"/>.</summary>
    Task<IReadOnlyList<ObjectInfo>> ListAsync(string prefix, CancellationToken cancellationToken = default);
}

/// <summary>Shared key validation for storage implementations.</summary>
internal static class ObjectKeyValidator
{
    public static void Validate(string key)
    {
        if (string.IsNullOrWhiteSpace(key))
        {
            throw new ArgumentException("Storage key cannot be empty.", nameof(key));
        }

        if (key.StartsWith('/') || key.StartsWith('\\'))
        {
            throw new ArgumentException("Storage key cannot be rooted.", nameof(key));
        }

        foreach (var segment in key.Split('/', '\\'))
        {
            if (segment == "..")
            {
                throw new ArgumentException("Storage key cannot contain '..' segments.", nameof(key));
            }
        }
    }
}
