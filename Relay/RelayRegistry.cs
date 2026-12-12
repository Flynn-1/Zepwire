using System.Text.Json;
using StackExchange.Redis;

namespace Zepwire.Relay;

/// <summary>Live metrics snapshot published to the registry.</summary>
public sealed record RelayMetrics(
    int ActiveSessions,
    long TotalSessions,
    double ThroughputBytesPerSecond,
    double CpuPercent);

/// <summary>
/// Publishes this relay's presence and load to Redis so core instances can
/// discover relays and score them for lowest-latency selection. Heartbeat
/// every 5 seconds with a 15-second TTL: a dead relay disappears on its own.
/// </summary>
public sealed class RelayRegistry : BackgroundService
{
    private readonly IConnectionMultiplexer _redis;
    private readonly RelaySessionManager _sessions;
    private readonly RelayOptions _options;
    private readonly ILogger<RelayRegistry> _logger;
    private readonly Func<RelayMetrics> _metricsFactory;
    private volatile bool _draining;

    public RelayRegistry(
        IConnectionMultiplexer redis,
        RelaySessionManager sessions,
        RelayOptions options,
        ILogger<RelayRegistry> logger,
        Func<RelayMetrics> metricsFactory)
    {
        _redis = redis;
        _sessions = sessions;
        _options = options;
        _logger = logger;
        _metricsFactory = metricsFactory;
    }

    public void MarkDraining() => _draining = true;

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        using var timer = new PeriodicTimer(TimeSpan.FromSeconds(5));
        while (!stoppingToken.IsCancellationRequested)
        {
            try
            {
                await PublishAsync(stoppingToken);
            }
            catch (OperationCanceledException)
            {
                break;
            }
            catch (Exception ex)
            {
                _logger.LogWarning(ex, "Relay registry heartbeat failed; will retry.");
            }

            if (!await timer.WaitForNextTickAsync(stoppingToken))
            {
                break;
            }
        }
    }

    private async Task PublishAsync(CancellationToken cancellationToken)
    {
        var metrics = _metricsFactory();
        var payload = new
        {
            Id = _options.Id,
            Url = _options.AdvertisedUrl,
            Region = _options.Region,
            Draining = _draining,
            ActiveSessions = metrics.ActiveSessions,
            TotalSessions = metrics.TotalSessions,
            ThroughputBytesPerSecond = metrics.ThroughputBytesPerSecond,
            CpuPercent = metrics.CpuPercent,
            UpdatedAt = DateTimeOffset.UtcNow
        };

        var db = _redis.GetDatabase();
        var json = JsonSerializer.Serialize(payload);
        await db.StringSetAsync($"relay:{_options.Id}", json, TimeSpan.FromSeconds(15));
        await db.SetAddAsync("relay_ids", _options.Id);
        _sessions.RollThroughputWindow();
        cancellationToken.ThrowIfCancellationRequested();
    }
}

/// <summary>Relay process configuration (bound from the <c>Relay</c> section).</summary>
public sealed class RelayOptions
{
    public const string SectionName = "Relay";

    public string Id { get; set; } = string.Empty;
    public string AdvertisedUrl { get; set; } = string.Empty;
    public string Region { get; set; } = string.Empty;
    public string SharedSecret { get; set; } = string.Empty;
    public int MaxSessions { get; set; } = 10000;
}
