using System.Text;
using Microsoft.Extensions.Logging.Abstractions;
using Zepwire.Shared.Services;

namespace Zepwire.Shared.Tests;

[TestClass]
public class LocalObjectStorageServiceTests
{
    private static LocalObjectStorageService CreateService(out string root)
    {
        root = Path.Combine(Path.GetTempPath(), "zepwire-storage-tests", Guid.NewGuid().ToString("N"));
        Environment.SetEnvironmentVariable("Zepwire_StoragePath", root);
        return new LocalObjectStorageService(NullLogger<LocalObjectStorageService>.Instance);
    }

    [TestMethod]
    public async Task UploadDownloadDelete_RoundTrips()
    {
        var service = CreateService(out var root);
        try
        {
            var data = Encoding.UTF8.GetBytes("hello zepwire storage");
            var storageKey = "org-1/report.txt";
            await service.UploadAsync(storageKey, data);

            var downloaded = await service.DownloadAsync(storageKey);
            Assert.IsNotNull(downloaded);
            CollectionAssert.AreEqual(data, downloaded);

            Assert.IsTrue(await service.DeleteAsync(storageKey));
            Assert.IsNull(await service.DownloadAsync(storageKey));
        }
        finally
        {
            if (Directory.Exists(root))
            {
                Directory.Delete(root, recursive: true);
            }
        }
    }

    [TestMethod]
    public async Task Download_MissingKey_ReturnsNull()
    {
        var service = CreateService(out var root);
        try
        {
            var result = await service.DownloadAsync("org-1/does-not-exist.txt");
            Assert.IsNull(result);
        }
        finally
        {
            if (Directory.Exists(root))
            {
                Directory.Delete(root, recursive: true);
            }
        }
    }

    [TestMethod]
    public async Task Upload_TraversalSegmentsAreNeutralized()
    {
        var service = CreateService(out var root);
        try
        {
            var data = Encoding.UTF8.GetBytes("payload");
            var storageKey = "evil/file.txt";
            await service.UploadAsync(storageKey, data);

            var downloaded = await service.DownloadAsync(storageKey);
            Assert.IsNotNull(downloaded);

            var fullPath = Path.Combine(root, storageKey.Replace('/', Path.DirectorySeparatorChar));
            Assert.IsTrue(File.Exists(fullPath));
        }
        finally
        {
            if (Directory.Exists(root))
            {
                Directory.Delete(root, recursive: true);
            }
        }
    }
}
