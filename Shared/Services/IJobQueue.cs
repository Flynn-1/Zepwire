namespace Zepwire.Shared.Services;

public record JobMessage(
    string Type,
    string Payload,
    string? TargetId = null,
    DateTimeOffset CreatedAt = default);

public interface IJobQueue
{
    ValueTask PublishAsync(
        JobMessage message,
        CancellationToken cancellationToken = default);

    IAsyncEnumerable<JobMessage> ConsumeAllAsync(CancellationToken cancellationToken);
}
