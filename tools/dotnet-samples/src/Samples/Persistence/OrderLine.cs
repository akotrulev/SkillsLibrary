namespace Samples.Persistence;

public sealed class OrderLine
{
    public required Guid Id { get; init; }
    public Guid OrderId { get; private set; }
    public required Guid ProductId { get; init; }
    public required int Quantity { get; init; }
    public required long UnitPriceMinor { get; init; }
}
