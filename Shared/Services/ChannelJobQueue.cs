using System.Threading.Channels;

namespace Zepwire.Shared.Services;

public class ChannelJobQueue : IJobQueue
{
    private readonly Channel<JobMessage> _channel;

    public ChannelJobQueue(int capacity = 10000)
    {
        _channel = Channel.CreateBounded<JobMessage>(new BoundedChannelOptions(capacity)
        {
            FullMode = BoundedChannelFullMode.Wait,
            SingleReader = true,
            SingleWriter = false
        });
    }

    public ValueTask PublishAsync(
        JobMessage message,
        CancellationToken cancellationToken = default)
    {
        return _channel.Writer.WriteAsync(message, cancellationToken);
    }

    public IAsyncEnumerable<JobMessage> ConsumeAllAsync(CancellationToken cancellationToken)
    {
        return _channel.Reader.ReadAllAsync(cancellationToken);
    }
}
