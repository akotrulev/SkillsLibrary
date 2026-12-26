namespace Samples.Concurrency;

public sealed class InboxMessage
{
    public required string Consumer { get; init; }
    public required Guid MessageId { get; init; }
    public required DateTimeOffset ReceivedAt { get; init; }
}
