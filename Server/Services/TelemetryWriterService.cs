using Zepwire.Server.Services.Domain;
using Zepwire.Shared.Dtos;

namespace Zepwire.Server.Services;

/// <summary>
/// Drains the telemetry ingestion queue on a short interval, coalesces to
/// the latest DTO per device, and applies the batch through
/// <see cref="IDeviceDataService.AddOrUpdateDevicesBatchAsync"/> — one
/// transaction per batch instead of one per heartbeat.
/// </summary>
public class TelemetryWriterService : BackgroundService
{
    private const int MaxBatchSize = 5000;
    private static readonly TimeSpan DrainInterval = TimeSpan.FromSeconds(2);

    private readonly TelemetryIngestionService _ingestion;
    private readonly IServiceScopeFactory _scopeFactory;
    private readonly ILogger<TelemetryWriterService> _logger;

    public TelemetryWriterService(
        TelemetryIngestionService ingestion,
        IServiceScopeFactory scopeFactory,
        ILogger<TelemetryWriterService> logger)
    {
        _ingestion = ingestion;
        _scopeFactory = scopeFactory;
        _logger = logger;
    }

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        using var timer = new PeriodicTimer(DrainInterval);

        while (!stoppingToken.IsCancellationRequested)
        {
            try
            {
                await timer.WaitForNextTickAsync(stoppingToken);
                await DrainOnceAsync(stoppingToken);
            }
            catch (OperationCanceledException)
            {
                break;
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Telemetry writer drain failed; will retry on next tick.");
            }
        }
    }

    private async Task DrainOnceAsync(CancellationToken stoppingToken)
    {
        var reader = _ingestion.Reader;
        if (reader.Count == 0)
        {
            return;
        }

        var latestByDevice = new Dictionary<string, DeviceClientDto>();
        var drained = 0;

        while (drained < MaxBatchSize && reader.TryRead(out var dto))
        {
            drained++;
            if (!string.IsNullOrWhiteSpace(dto.ID))
            {
                latestByDevice[dto.ID] = dto;
            }
        }

        if (latestByDevice.Count == 0)
        {
            return;
        }

        using var scope = _scopeFactory.CreateScope();
        var deviceService = scope.ServiceProvider.GetRequiredService<IDeviceDataService>();

        var updated = await deviceService.AddOrUpdateDevicesBatchAsync(latestByDevice.Values.ToList());

        _logger.LogDebug(
            "Telemetry batch applied: {Drained} heartbeat(s) drained, {Devices} device(s) coalesced, {Updated} updated.",
            drained, latestByDevice.Count, updated);
    }
}
