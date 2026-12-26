namespace Samples.Concurrency;

public sealed class JobLease
{
    public required string Name { get; init; }
    public required Guid Holder { get; init; }
    public required DateTimeOffset ExpiresAt { get; init; }
}
