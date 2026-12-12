using Microsoft.VisualStudio.TestTools.UnitTesting;
using System;
using System.IO;
using System.Text;
using System.Threading.Tasks;
using Zepwire.Server.Services.Storage;

namespace Zepwire.Server.Tests;

[TestClass]
public class ObjectStorageTests
{
    private string _root = null!;

    [TestInitialize]
    public void Setup()
    {
        _root = Path.Combine(Path.GetTempPath(), $"zepwire_storage_tests_{Guid.NewGuid():N}");
        Directory.CreateDirectory(_root);
    }

    [TestCleanup]
    public void Cleanup()
    {
        try { Directory.Delete(_root, recursive: true); } catch { }
    }

    private LocalObjectStorage CreateStorage() => new(_root);

    private static MemoryStream StreamOf(string content)
        => new(Encoding.UTF8.GetBytes(content));

    [TestMethod]
    public async Task PutGetRoundTrip_PreservesContent()
    {
        var storage = CreateStorage();
        await storage.PutAsync("recordings/org-1/2026-12-12/test.webm.enc", StreamOf("hello-storage"), "application/octet-stream");

        Assert.IsTrue(await storage.ExistsAsync("recordings/org-1/2026-12-12/test.webm.enc"));

        await using var stream = await storage.GetAsync("recordings/org-1/2026-12-12/test.webm.enc");
        Assert.IsNotNull(stream);
        using var reader = new StreamReader(stream!);
        Assert.AreEqual("hello-storage", await reader.ReadToEndAsync());
    }

    [TestMethod]
    public async Task GetRange_ReturnsOnlyRequestedBytes()
    {
        var storage = CreateStorage();
        await storage.PutAsync("recordings/org-1/data.bin", StreamOf("0123456789abcdef"), "application/octet-stream");

        await using var stream = await storage.GetRangeAsync("recordings/org-1/data.bin", 4, 4);
        Assert.IsNotNull(stream);
        var buffer = new byte[16];
        var read = await stream!.ReadAsync(buffer);
        Assert.AreEqual(4, read);
        Assert.AreEqual("4567", Encoding.UTF8.GetString(buffer, 0, read));
    }

    [TestMethod]
    public async Task List_ReturnsMatchingPrefixOnly()
    {
        var storage = CreateStorage();
        await storage.PutAsync("recordings/org-1/a.webm.enc", StreamOf("a"), "application/octet-stream");
        await storage.PutAsync("recordings/org-1/b.webm.enc", StreamOf("bb"), "application/octet-stream");
        await storage.PutAsync("recordings/org-2/c.webm.enc", StreamOf("ccc"), "application/octet-stream");
        await storage.PutAsync("backups/backup1.db", StreamOf("db"), "application/octet-stream");

        var recordings = await storage.ListAsync("recordings/org-1/");
        Assert.AreEqual(2, recordings.Count);

        var backups = await storage.ListAsync("backups/");
        Assert.AreEqual(1, backups.Count);
        Assert.AreEqual(2, backups[0].Size);
    }

    [TestMethod]
    public async Task Delete_RemovesObject()
    {
        var storage = CreateStorage();
        await storage.PutAsync("recordings/org-1/a.webm.enc", StreamOf("a"), "application/octet-stream");

        await storage.DeleteAsync("recordings/org-1/a.webm.enc");

        Assert.IsFalse(await storage.ExistsAsync("recordings/org-1/a.webm.enc"));
        Assert.IsNull(await storage.GetAsync("recordings/org-1/a.webm.enc"));
    }

    [TestMethod]
    public async Task Get_MissingKey_ReturnsNull()
    {
        var storage = CreateStorage();
        Assert.IsNull(await storage.GetAsync("recordings/org-1/missing.webm.enc"));
        Assert.IsFalse(await storage.ExistsAsync("recordings/org-1/missing.webm.enc"));
    }

    [TestMethod]
    public async Task TraversalKeys_AreRejected()
    {
        var storage = CreateStorage();

        await Assert.ThrowsExactlyAsync<ArgumentException>(
            () => storage.PutAsync("../escape.txt", StreamOf("x"), "text/plain"));
        await Assert.ThrowsExactlyAsync<ArgumentException>(
            () => storage.PutAsync("recordings/org-1/../../escape.txt", StreamOf("x"), "text/plain"));
        await Assert.ThrowsExactlyAsync<ArgumentException>(
            () => storage.PutAsync("/absolute/path.txt", StreamOf("x"), "text/plain"));
        await Assert.ThrowsExactlyAsync<ArgumentException>(
            () => storage.GetAsync("../escape.txt"));
    }
}
