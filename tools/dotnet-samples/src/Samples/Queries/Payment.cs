namespace Samples.Queries;

public sealed class Payment
{
    public required Guid Id { get; init; }
    public required Guid CustomerId { get; init; }
    public required string Reference { get; init; }
    public required string Currency { get; init; }
    public required long AmountMinor { get; init; }
    public required DateTimeOffset DueAt { get; init; }
    public required PaymentStatus Status { get; init; }
}
