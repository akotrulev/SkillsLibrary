using Samples.Persistence;

namespace Samples.Patterns;

public sealed class PlaceOrderHandler(OrdersDbContext db, TimeProvider clock)
{
    public async Task<Guid> HandleAsync(PlaceOrder command, CancellationToken ct)
    {
        var order = Order.Place(
            command.CustomerId, command.Currency, command.ExchangeRate, command.Lines, clock.GetUtcNow());
        db.Orders.Add(order);
        await db.SaveChangesAsync(ct);
        return order.Id;
    }
}
