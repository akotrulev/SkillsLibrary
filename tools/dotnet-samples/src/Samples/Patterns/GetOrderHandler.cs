using Microsoft.EntityFrameworkCore;
using Samples.Persistence;

namespace Samples.Patterns;

public sealed class GetOrderHandler(OrdersDbContext db)
{
    public Task<OrderListItem?> HandleAsync(GetOrder query, CancellationToken ct) =>
        db.Orders.AsNoTracking()
            .Where(o => o.Id == query.OrderId && o.CustomerId == query.CustomerId)
            .Select(o => new OrderListItem(o.Id, o.Status, o.TotalMinor, o.Currency, o.PlacedAt))
            .FirstOrDefaultAsync(ct);
}
