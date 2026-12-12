using System.Threading.Channels;
using Zepwire.Shared.Dtos;

namespace Zepwire.Server.Services;

/// <summary>
/// Bounded in-memory queue for device heartbeat DTOs. The agent hub enqueues
/// heartbeats here instead of writing to the database synchronously;
/// <see cref="TelemetryWriterService"/> drains the queue and applies them in
/// batches. When the queue is full, new items are dropped (and the drop is
/// logged, throttled) — safe because heartbeats are latest-wins state that
/// the agent re-sends every few minutes.
/// </summary>
public class TelemetryIngestionService
{
    private readonly Channel<DeviceClientDto> _channel;
    private readonly ILogger<TelemetryIngestionService> _logger;
    private long _droppedCount;
    private long _lastDropLogTicks;

    public TelemetryIngestionService(ILogger<TelemetryIngestionService> logger)
    {
        _logger = logger;
        _channel = Channel.CreateBounded<DeviceClientDto>(new BoundedChannelOptions(50_000)
        {
            FullMode = BoundedChannelFullMode.DropWrite,
            SingleReader = true,
            SingleWriter = false
        });
    }

    public ChannelReader<DeviceClientDto> Reader => _channel.Reader;

    public bool Enqueue(DeviceClientDto dto)
    {
        if (_channel.Writer.TryWrite(dto))
        {
            return true;
        }

        var dropped = Interlocked.Increment(ref _droppedCount);
        var now = Environment.TickCount64;
        var last = Interlocked.Read(ref _lastDropLogTicks);
        if (now - last > 60_000 && Interlocked.CompareExchange(ref _lastDropLogTicks, now, last) == last)
        {
            _logger.LogWarning(
                "Telemetry ingestion queue full; dropped {DroppedCount} heartbeat(s) so far (latest-wins, agents re-send).",
                dropped);
        }

        return false;
    }
}
