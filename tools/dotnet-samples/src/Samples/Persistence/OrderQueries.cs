using Microsoft.EntityFrameworkCore;

namespace Samples.Persistence;

public sealed class OrderQueries(OrdersDbContext db)
{
    public const int MaxPageSize = 100;

    public async Task<IReadOnlyList<OrderListItem>> FirstPageAsync(Guid customerId, int take, CancellationToken ct) =>
        await db.Orders.AsNoTracking()
            .Where(o => o.CustomerId == customerId)
            .OrderByDescending(o => o.PlacedAt).ThenByDescending(o => o.Id)
            .Take(Math.Clamp(take, 1, MaxPageSize))
            .Select(o => new OrderListItem(o.Id, o.Status, o.TotalMinor, o.Currency, o.PlacedAt))
            .ToListAsync(ct);

    public async Task<IReadOnlyList<OrderListItem>> NextPageAsync(
        Guid customerId, OrderCursor last, int take, CancellationToken ct) =>
        await db.Orders.AsNoTracking()
            .Where(o => o.CustomerId == customerId
                && EF.Functions.LessThan(
                    ValueTuple.Create(o.PlacedAt, o.Id),
                    ValueTuple.Create(last.PlacedAt, last.Id)))
            .OrderByDescending(o => o.PlacedAt).ThenByDescending(o => o.Id)
            .Take(Math.Clamp(take, 1, MaxPageSize))
            .Select(o => new OrderListItem(o.Id, o.Status, o.TotalMinor, o.Currency, o.PlacedAt))
            .ToListAsync(ct);

    public async Task<IReadOnlyList<OrderWithLines>> LatestWithLinesAsync(
        Guid customerId, int take, CancellationToken ct) =>
        await db.Orders.AsNoTracking()
            .Where(o => o.CustomerId == customerId)
            .OrderByDescending(o => o.PlacedAt).ThenByDescending(o => o.Id)
            .Take(Math.Clamp(take, 1, MaxPageSize))
            .Select(o => new OrderWithLines(
                o.Id, o.Lines.Select(l => new OrderLineItem(l.ProductId, l.Quantity)).ToList()))
            .ToListAsync(ct);
}
