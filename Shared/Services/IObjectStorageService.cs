namespace Zepwire.Shared.Services;

public interface IObjectStorageService
{
    Task UploadAsync(
        string storageKey,
        byte[] fileContents,
        CancellationToken cancellationToken = default);

    Task<byte[]?> DownloadAsync(
        string storageKey,
        CancellationToken cancellationToken = default);

    Task<bool> DeleteAsync(
        string storageKey,
        CancellationToken cancellationToken = default);
}
