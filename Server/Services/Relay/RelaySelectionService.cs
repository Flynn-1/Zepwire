namespace Zepwire.Server.Services.Relay;

/// <summary>
/// Picks the best media relay for a session from viewer-measured round-trip
/// times plus live relay load. Score = RTT + load penalty, where the load
/// penalty grows with active sessions and current throughput so busy relays
/// shed new sessions to idle ones. Draining relays are excluded.
/// </summary>
public interface IRelaySelectionService
{
    RelayInfo? SelectBest(IReadOnlyDictionary<string, long> viewerRttByRelayUrl);
}

public sealed class RelaySelectionService : IRelaySelectionService
{
    private readonly IRelayRegistryReader _registry;
    private readonly ILogger<RelaySelectionService> _logger;

    public RelaySelectionService(IRelayRegistryReader registry, ILogger<RelaySelectionService> logger)
    {
        _registry = registry;
        _logger = logger;
    }

    public RelayInfo? SelectBest(IReadOnlyDictionary<string, long> viewerRttByRelayUrl)
    {
        var relays = _registry.GetRelaysAsync().GetAwaiter().GetResult();
        if (relays.Count == 0)
        {
            return null;
        }

        RelayInfo? best = null;
        var bestScore = double.MaxValue;

        foreach (var relay in relays)
        {
            if (relay.Draining)
            {
                continue;
            }

            // Prefer relays the viewer actually measured; unmeasured relays
            // get a neutral RTT so a measured one wins when available.
            var rtt = viewerRttByRelayUrl.TryGetValue(relay.Url, out var measured)
                ? measured
                : 250;

            // Load penalty: each active session adds ~5ms, each Mbps of
            // current throughput adds ~2ms. Keeps hot relays from piling up.
            var loadPenalty = relay.ActiveSessions * 5.0
                + (relay.ThroughputBytesPerSecond / 1_000_000.0) * 2.0;

            var score = rtt + loadPenalty;
            if (score < bestScore)
            {
                bestScore = score;
                best = relay;
            }
        }

        if (best is not null)
        {
            _logger.LogDebug(
                "Selected relay {RelayId} ({Region}) score={Score:F1}ms rtt={Rtt}ms active={Active}.",
                best.Id, best.Region, bestScore,
                viewerRttByRelayUrl.TryGetValue(best.Url, out var r) ? r : -1,
                best.ActiveSessions);
        }

        return best;
    }
}
