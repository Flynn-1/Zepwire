using Microsoft.Extensions.Logging;

namespace Zepwire.Shared.Services;

public class LocalObjectStorageService : IObjectStorageService
{
    private const string StorageRootEnvKey = "Zepwire_StoragePath";
    private const string DefaultStorageRoot = "ZepwireStorage";

    private readonly ILogger<LocalObjectStorageService> _logger;
    private readonly string _storageRoot;

    public LocalObjectStorageService(ILogger<LocalObjectStorageService> logger)
    {
        _logger = logger;

        var configuredRoot = Environment.GetEnvironmentVariable(StorageRootEnvKey);
        if (string.IsNullOrWhiteSpace(configuredRoot))
        {
            configuredRoot = DefaultStorageRoot;
        }

        _storageRoot = Path.IsPathRooted(configuredRoot)
            ? configuredRoot
            : Path.Combine(AppContext.BaseDirectory, configuredRoot);

        Directory.CreateDirectory(_storageRoot);
    }

    public Task UploadAsync(
        string storageKey,
        byte[] fileContents,
        CancellationToken cancellationToken = default)
    {
        var destinationPath = BuildFullPath(storageKey);

        Directory.CreateDirectory(Path.GetDirectoryName(destinationPath)!);
        File.WriteAllBytes(destinationPath, fileContents);

        _logger.LogDebug("Stored file {StorageKey} to local object storage.", storageKey);
        return Task.CompletedTask;
    }

    public Task<byte[]?> DownloadAsync(
        string storageKey,
        CancellationToken cancellationToken = default)
    {
        var fullPath = BuildFullPath(storageKey);
        if (!File.Exists(fullPath))
        {
            _logger.LogWarning("Requested local object storage key {StorageKey} does not exist.", storageKey);
            return Task.FromResult<byte[]?>(null);
        }

        return Task.FromResult<byte[]?>(File.ReadAllBytes(fullPath));
    }

    public Task<bool> DeleteAsync(
        string storageKey,
        CancellationToken cancellationToken = default)
    {
        var fullPath = BuildFullPath(storageKey);
        if (!File.Exists(fullPath))
        {
            return Task.FromResult(false);
        }

        File.Delete(fullPath);
        _logger.LogDebug("Deleted local object storage key {StorageKey}.", storageKey);
        return Task.FromResult(true);
    }

    private string BuildFullPath(string storageKey)
    {
        var safeSegments = storageKey
            .Replace('\\', '/')
            .Split('/', StringSplitOptions.RemoveEmptyEntries)
            .Where(segment => segment != "..")
            .Select(SanitizeFileName)
            .Where(segment => !string.IsNullOrWhiteSpace(segment))
            .ToArray();

        if (safeSegments.Length == 0)
        {
            safeSegments = new[] { "file" };
        }

        return Path.Combine(
            _storageRoot,
            Path.Combine(safeSegments));
    }

    private static string SanitizeFileName(string fileName)
    {
        var invalidChars = Path.GetInvalidFileNameChars();
        var sanitized = new string(fileName
            .Where(c => !invalidChars.Contains(c))
            .ToArray());

        return string.IsNullOrWhiteSpace(sanitized) ? "file" : sanitized;
    }

    private static string SanitizeSegment(string segment)
    {
        var parts = segment
            .Replace('\\', '/')
            .Split('/', StringSplitOptions.RemoveEmptyEntries)
            .Where(part => part != "..");

        var joined = string.Concat(parts);
        var sanitized = SanitizeFileName(joined);

        return string.IsNullOrWhiteSpace(sanitized) ? "shared" : sanitized;
    }
}
