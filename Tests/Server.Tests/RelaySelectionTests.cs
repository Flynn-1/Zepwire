using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using System;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;
using Zepwire.Server.Services.Relay;

namespace Zepwire.Server.Tests;

[TestClass]
public class RelaySelectionTests
{
    private sealed class StubRegistryReader : IRelayRegistryReader
    {
        private readonly IReadOnlyList<RelayInfo> _relays;
        public StubRegistryReader(params RelayInfo[] relays) => _relays = relays;
        public Task<IReadOnlyList<RelayInfo>> GetRelaysAsync(CancellationToken cancellationToken = default)
            => Task.FromResult(_relays);
    }

    private static RelayInfo Relay(string id, string url, int activeSessions = 0, double throughputBps = 0, bool draining = false)
        => new(id, url, "test-region", draining, activeSessions, 0, throughputBps, 0);

    private static RelaySelectionService CreateService(params RelayInfo[] relays)
        => new(new StubRegistryReader(relays), NullLogger<RelaySelectionService>.Instance);

    [TestMethod]
    public void SelectBest_PicksLowestRtt()
    {
        var service = CreateService(
            Relay("a", "https://relay-a.example.com"),
            Relay("b", "https://relay-b.example.com"));

        var best = service.SelectBest(new Dictionary<string, long>
        {
            ["https://relay-a.example.com"] = 120,
            ["https://relay-b.example.com"] = 30
        });

        Assert.AreEqual("b", best?.Id);
    }

    [TestMethod]
    public void SelectBest_LoadPenaltyAvoidsBusyRelay()
    {
        // Relay A is closer but heavily loaded; relay B should win.
        var service = CreateService(
            Relay("a", "https://relay-a.example.com", activeSessions: 100),
            Relay("b", "https://relay-b.example.com", activeSessions: 0));

        var best = service.SelectBest(new Dictionary<string, long>
        {
            ["https://relay-a.example.com"] = 20,
            ["https://relay-b.example.com"] = 60
        });

        Assert.AreEqual("b", best?.Id);
    }

    [TestMethod]
    public void SelectBest_SkipsDrainingRelays()
    {
        var service = CreateService(
            Relay("a", "https://relay-a.example.com", draining: true),
            Relay("b", "https://relay-b.example.com"));

        var best = service.SelectBest(new Dictionary<string, long>
        {
            ["https://relay-a.example.com"] = 5,
            ["https://relay-b.example.com"] = 90
        });

        Assert.AreEqual("b", best?.Id);
    }

    [TestMethod]
    public void SelectBest_NoRelays_ReturnsNull()
    {
        var service = CreateService();
        Assert.IsNull(service.SelectBest(new Dictionary<string, long>()));
    }

    [TestMethod]
    public void TokenMinter_DisabledWithoutSecret()
    {
        var config = new ConfigurationBuilder().Build();
        var minter = new RelayTokenMinter(config);
        Assert.IsFalse(minter.IsEnabled);
    }

    [TestMethod]
    public void TokenMinter_MintsWellFormedToken()
    {
        var config = new ConfigurationBuilder()
            .AddInMemoryCollection(new Dictionary<string, string?>
            {
                ["Relay:SharedSecret"] = "test-secret"
            })
            .Build();
        var minter = new RelayTokenMinter(config);

        Assert.IsTrue(minter.IsEnabled);
        var token = minter.Mint("session-123", "viewer", TimeSpan.FromMinutes(5));
        var parts = token.Split('.');
        Assert.AreEqual(4, parts.Length);
        Assert.AreEqual("session-123", parts[0]);
        Assert.AreEqual("viewer", parts[2]);
    }
}
