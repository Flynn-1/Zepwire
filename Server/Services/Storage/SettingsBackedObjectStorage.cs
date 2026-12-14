namespace Zepwire.Server.Services.Storage;

/// <summary>
/// <see cref="IObjectStorage"/> facade that resolves the concrete backend
/// (local disk or S3-compatible) from current server settings on every
/// operation, rebuilding the inner client when the storage settings change.
/// This lets administrators switch providers from Server Config without a
/// restart. Settings values win over the <c>Storage</c> configuration
/// section, which acts as the fallback default.
/// </summary>
public sealed class SettingsBackedObjectStorage : IObjectStorage
{
    private readonly IServiceScopeFactory _scopeFactory;
    private readonly ObjectStorageOptions _fallback;
    private readonly ILogger<SettingsBackedObjectStorage> _logger;
    private readonly ILogger<S3ObjectStorage> _s3Logger;
    private readonly object _lock = new();

    private IObjectStorage? _inner;
    private string? _fingerprint;

    public SettingsBackedObjectStorage(
        IServiceScopeFactory scopeFactory,
        Microsoft.Extensions.Options.IOptions<ObjectStorageOptions> fallback,
        ILogger<SettingsBackedObjectStorage> logger,
        ILogger<S3ObjectStorage> s3Logger)
    {
        _scopeFactory = scopeFactory;
        _fallback = fallback.Value;
        _logger = logger;
        _s3Logger = s3Logger;
    }

    private async Task<IObjectStorage> ResolveAsync(CancellationToken cancellationToken)
    {
        using var scope = _scopeFactory.CreateScope();
        var dataService = scope.ServiceProvider.GetRequiredService<IDataService>();
        var settings = await dataService.GetSettings();

        var provider = string.IsNullOrWhiteSpace(settings.StorageProvider) ? _fallback.Provider : settings.StorageProvider;
        var bucket = string.IsNullOrWhiteSpace(settings.StorageBucket) ? _fallback.Bucket : settings.StorageBucket;
        var endpoint = string.IsNullOrWhiteSpace(settings.StorageEndpoint) ? _fallback.Endpoint : settings.StorageEndpoint;
        var region = string.IsNullOrWhiteSpace(settings.StorageRegion) ? _fallback.Region : settings.StorageRegion;
        var accessKey = string.IsNullOrWhiteSpace(settings.StorageAccessKey) ? _fallback.AccessKey : settings.StorageAccessKey;
        var secretKey = string.IsNullOrWhiteSpace(settings.StorageSecretKey) ? _fallback.SecretKey : settings.StorageSecretKey;
        var localRoot = string.IsNullOrWhiteSpace(settings.StorageLocalRoot) ? _fallback.LocalRoot : settings.StorageLocalRoot;

        var fingerprint = string.Join('|', provider, bucket, endpoint, region, accessKey, secretKey, localRoot);

        lock (_lock)
        {
            if (_inner is not null && string.Equals(_fingerprint, fingerprint, StringComparison.Ordinal))
            {
                return _inner;
            }

            if (_inner is IDisposable disposable)
            {
                disposable.Dispose();
            }

            _inner = string.Equals(provider, "s3", StringComparison.OrdinalIgnoreCase)
                ? new S3ObjectStorage(bucket, endpoint, region, accessKey, secretKey, _s3Logger)
                : new LocalObjectStorage(string.IsNullOrWhiteSpace(localRoot) ? DefaultLocalRoot() : localRoot);
            _fingerprint = fingerprint;
            _logger.LogInformation("Object storage backend resolved: provider={Provider}.", provider);
            return _inner;
        }
    }

    private static string DefaultLocalRoot()
        => Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "AppData");

    public async Task PutAsync(string key, Stream content, string contentType, CancellationToken cancellationToken = default)
        => await (await ResolveAsync(cancellationToken)).PutAsync(key, content, contentType, cancellationToken);

    public async Task<Stream?> GetAsync(string key, CancellationToken cancellationToken = default)
        => await (await ResolveAsync(cancellationToken)).GetAsync(key, cancellationToken);

    public async Task<Stream?> GetRangeAsync(string key, long offset, int count, CancellationToken cancellationToken = default)
        => await (await ResolveAsync(cancellationToken)).GetRangeAsync(key, offset, count, cancellationToken);

    public async Task<bool> ExistsAsync(string key, CancellationToken cancellationToken = default)
        => await (await ResolveAsync(cancellationToken)).ExistsAsync(key, cancellationToken);

    public async Task DeleteAsync(string key, CancellationToken cancellationToken = default)
        => await (await ResolveAsync(cancellationToken)).DeleteAsync(key, cancellationToken);

    public async Task<IReadOnlyList<ObjectInfo>> ListAsync(string prefix, CancellationToken cancellationToken = default)
        => await (await ResolveAsync(cancellationToken)).ListAsync(prefix, cancellationToken);
}
