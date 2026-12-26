namespace Samples.Concurrency;

public sealed class PointsAccount
{
    public required Guid CustomerId { get; init; }
    public int Points { get; private set; }
}
