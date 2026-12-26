using Samples.Persistence;

namespace Samples.Tests.Persistence;

public sealed class OrderBuilder
{
    public static readonly DateTimeOffset Noon = new(2026, 12, 1, 12, 0, 0, TimeSpan.Zero);

    private Guid _customerId = Guid.CreateVersion7();
    private decimal _exchangeRate = 1m;
    private DateTimeOffset _placedAt = Noon;

    public OrderBuilder ForCustomer(Guid customerId)
    {
        _customerId = customerId;
        return this;
    }

    public OrderBuilder WithExchangeRate(decimal exchangeRate)
    {
        _exchangeRate = exchangeRate;
        return this;
    }

    public OrderBuilder PlacedAt(DateTimeOffset placedAt)
    {
        _placedAt = placedAt;
        return this;
    }

    public Order Build() =>
        Order.Place(_customerId, "EUR", _exchangeRate, [new NewOrderLine(Guid.CreateVersion7(), 2, 1050)], _placedAt);
}
