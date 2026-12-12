using Microsoft.Extensions.Caching.Distributed;
using Microsoft.Extensions.Caching.Memory;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using System;
using System.Threading;
using System.Threading.Tasks;
using Zepwire.Server.Models;
using Zepwire.Server.Services;
using Zepwire.Shared.Services;

namespace Zepwire.Server.Tests;

[TestClass]
public class RemoteControlSessionCacheTests
{
    private static MemoryDistributedCache CreateDistributedCache()
        => new(Microsoft.Extensions.Options.Options.Create(new MemoryDistributedCacheOptions()));

    private static RemoteControlSessionCache CreateCache(IDistributedCache distributedCache)
        => new(new SystemTime(), NullLogger<RemoteControlSessionCache>.Instance, distributedCache);

    private static RemoteControlSession CreateSession(Guid id) => new()
    {
        UnattendedSessionId = id,
        AccessKey = "test-access-key",
        DeviceId = "device-1",
        MachineName = "TEST-PC",
        OrganizationId = "org-1",
        Mode = RemoteControlMode.Unattended
    };

    [TestMethod]
    public async Task CrossInstance_MaterializesSessionFromDistributedCache()
    {
        var distributed = CreateDistributedCache();
        var cacheA = CreateCache(distributed);
        var cacheB = CreateCache(distributed);
        var sessionId = Guid.NewGuid();
        var session = CreateSession(sessionId);
        session.AddViewer("viewer-conn-1");

        cacheA.TryAdd(sessionId.ToString(), session);
        // Write-through is fire-and-forget; give it a moment to land.
        await Task.Delay(300);

        Assert.IsTrue(cacheB.TryGetValue(sessionId.ToString(), out var materialized));
        Assert.AreEqual(sessionId, materialized!.UnattendedSessionId);
        Assert.AreEqual("device-1", materialized.DeviceId);
        Assert.IsTrue(materialized.ContainsViewer("viewer-conn-1"));
    }

    [TestMethod]
    public async Task CrossInstance_ReadySignalPropagatesViaPolling()
    {
        var distributed = CreateDistributedCache();
        var cacheA = CreateCache(distributed);
        var cacheB = CreateCache(distributed);
        var sessionId = Guid.NewGuid();
        var session = CreateSession(sessionId);

        cacheA.TryAdd(sessionId.ToString(), session);
        await Task.Delay(300);

        Assert.IsTrue(cacheB.TryGetValue(sessionId.ToString(), out var materialized));
        Assert.IsFalse(materialized!.IsReady);

        var waitTask = materialized.WaitForSessionReady(TimeSpan.FromSeconds(10));
        await Task.Delay(200);
        session.SetSessionReadyState(true);

        Assert.IsTrue(await waitTask, "Cross-instance ready signal did not propagate.");
    }

    [TestMethod]
    public async Task TryRemove_DeletesFromDistributedCache()
    {
        var distributed = CreateDistributedCache();
        var cacheA = CreateCache(distributed);
        var sessionId = Guid.NewGuid();

        cacheA.TryAdd(sessionId.ToString(), CreateSession(sessionId));
        await Task.Delay(300);

        Assert.IsTrue(cacheA.TryRemove(sessionId.ToString(), out _));
        await Task.Delay(300);

        var cacheB = CreateCache(distributed);
        Assert.IsFalse(cacheB.TryGetValue(sessionId.ToString(), out _));
    }

    [TestMethod]
    public async Task NoSessionCap_AllSessionsRetained()
    {
        var distributed = CreateDistributedCache();
        var cache = CreateCache(distributed);

        for (var i = 0; i < 150; i++)
        {
            var id = Guid.NewGuid();
            cache.TryAdd(id.ToString(), CreateSession(id));
        }

        var count = 0;
        foreach (var _ in cache.Sessions)
        {
            count++;
        }
        Assert.AreEqual(150, count);
    }

    [TestMethod]
    public void DtoRoundTrip_PreservesState()
    {
        var session = CreateSession(Guid.NewGuid());
        session.AddViewer("viewer-1");
        session.AddViewer("viewer-2");
        session.StreamOwnerInstanceId = "instance-b";
        session.StreamOwnerUrl = "https://server2.example.com";
        session.SetSessionReadyState(true);

        var restored = RemoteControlSession.FromDto(session.ToDto());

        Assert.AreEqual(session.UnattendedSessionId, restored.UnattendedSessionId);
        Assert.AreEqual(session.AccessKey, restored.AccessKey);
        Assert.AreEqual(session.DeviceId, restored.DeviceId);
        Assert.AreEqual(2, restored.ViewerList.Count);
        Assert.IsTrue(restored.IsReady);
        Assert.AreEqual("instance-b", restored.StreamOwnerInstanceId);
        Assert.AreEqual("https://server2.example.com", restored.StreamOwnerUrl);
    }
}
