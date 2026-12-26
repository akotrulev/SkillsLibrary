namespace Samples.Concurrency;

public sealed class Session
{
    public required Guid Id { get; init; }
    public required int WaitlistLimit { get; init; }
}
