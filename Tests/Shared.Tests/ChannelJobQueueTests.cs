using Zepwire.Shared.Services;

namespace Zepwire.Shared.Tests;

[TestClass]
public class ChannelJobQueueTests
{
    [TestMethod]
    public async Task PublishThenConsume_PreservesOrder()
    {
        var queue = new ChannelJobQueue();

        await queue.PublishAsync(new JobMessage("test", "payload-1"));
        await queue.PublishAsync(new JobMessage("test", "payload-2"));
        await queue.PublishAsync(new JobMessage("test", "payload-3"));

        var consumed = new List<JobMessage>();
        using var cts = new CancellationTokenSource(TimeSpan.FromSeconds(2));
        await foreach (var msg in queue.ConsumeAllAsync(cts.Token))
        {
            consumed.Add(msg);
            if (consumed.Count == 3)
            {
                break;
            }
        }

        Assert.AreEqual(3, consumed.Count);
        Assert.AreEqual("payload-1", consumed[0].Payload);
        Assert.AreEqual("payload-2", consumed[1].Payload);
        Assert.AreEqual("payload-3", consumed[2].Payload);
    }

    [TestMethod]
    public async Task Consume_ReturnsPublishedTypeAndTargetId()
    {
        var queue = new ChannelJobQueue();

        await queue.PublishAsync(new JobMessage("script-dispatch", "Dispatch due script runs.", "device-123"));

        using var cts = new CancellationTokenSource(TimeSpan.FromSeconds(2));
        await foreach (var msg in queue.ConsumeAllAsync(cts.Token))
        {
            Assert.AreEqual("script-dispatch", msg.Type);
            Assert.AreEqual("device-123", msg.TargetId);
            Assert.AreEqual("Dispatch due script runs.", msg.Payload);
            break;
        }
    }
}
