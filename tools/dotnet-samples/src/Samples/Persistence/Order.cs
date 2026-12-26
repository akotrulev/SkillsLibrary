namespace Samples.Persistence;

public sealed class Order
{
    private readonly List<OrderLine> _lines = [];

    private Order() { }

    public required Guid Id { get; init; }
    public required Guid CustomerId { get; init; }
    public required string Currency { get; init; }
    public required decimal ExchangeRate { get; init; }
    public required long TotalMinor { get; init; }
    public required DateTimeOffset PlacedAt { get; init; }
    public OrderStatus Status { get; private set; } = OrderStatus.Pending;
    public uint Version { get; private set; }
    public IReadOnlyList<OrderLine> Lines => _lines;

    public static Order Place(
        Guid customerId, string currency, decimal exchangeRate, IReadOnlyCollection<NewOrderLine> lines, DateTimeOffset now)
    {
        var order = new Order
        {
            Id = Guid.CreateVersion7(now),
            CustomerId = customerId,
            Currency = currency,
            ExchangeRate = exchangeRate,
            TotalMinor = lines.Sum(line => checked(line.UnitPriceMinor * line.Quantity)),
            PlacedAt = now,
        };
        order._lines.AddRange(lines.Select(line => new OrderLine
        {
            Id = Guid.CreateVersion7(now),
            ProductId = line.ProductId,
            Quantity = line.Quantity,
            UnitPriceMinor = line.UnitPriceMinor,
        }));
        return order;
    }

    public bool TryCancel()
    {
        if (Status != OrderStatus.Pending) return false;
        Status = OrderStatus.Cancelled;
        return true;
    }
}
