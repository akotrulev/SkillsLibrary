namespace Samples.Concurrency;

public sealed class WaitlistEntry
{
    public required Guid SessionId { get; init; }
    public required Guid CustomerId { get; init; }
    public required DateTimeOffset JoinedAt { get; init; }
}
