namespace Samples.Caching;

public sealed class Price
{
    public required Guid Id { get; init; }
    public required Guid TenantId { get; init; }
    public required string Sku { get; init; }
    public required string Currency { get; init; }
    public required long AmountMinor { get; init; }
}
