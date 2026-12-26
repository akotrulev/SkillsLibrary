using Microsoft.EntityFrameworkCore;

namespace Samples.Persistence;

public sealed class OrderQueries(OrdersDbContext db)
{
    public async Task<IReadOnlyList<OrderListItem>> FirstPageAsync(Guid customerId, int take, CancellationToken ct) =>
        await db.Orders.AsNoTracking().FirstPage(customerId, take).ToListAsync(ct);

    public async Task<IReadOnlyList<OrderListItem>> NextPageAsync(
        Guid customerId, OrderCursor last, int take, CancellationToken ct) =>
        await db.Orders.AsNoTracking().NextPage(customerId, last, take).ToListAsync(ct);

    public async Task<IReadOnlyList<OrderWithLines>> LatestWithLinesAsync(
        Guid customerId, int take, CancellationToken ct) =>
        await db.Orders.AsNoTracking()
            .Where(o => o.CustomerId == customerId)
            .OrderByDescending(o => o.PlacedAt).ThenByDescending(o => o.Id)
            .Take(Math.Clamp(take, 1, OrderPages.MaxPageSize))
            .Select(o => new OrderWithLines(
                o.Id, o.Lines.Select(l => new OrderLineItem(l.ProductId, l.Quantity)).ToList()))
            .ToListAsync(ct);
}
