using Microsoft.EntityFrameworkCore;
using Samples.Persistence;

namespace Samples.Patterns;

public sealed class OrderRepository(OrdersDbContext db, TimeProvider clock) : IOrderRepository
{
    private const int MaxTake = 100;

    public Task<Order?> FindAsync(Guid id, CancellationToken ct) =>
        db.Orders.FirstOrDefaultAsync(o => o.Id == id, ct);

    public async Task<IReadOnlyList<Order>> RecentAsync(Guid customerId, int take, CancellationToken ct)
    {
        var since = clock.GetUtcNow().AddDays(-30);
        return await db.Orders.AsNoTracking()
            .Where(o => o.CustomerId == customerId && o.PlacedAt >= since)
            .OrderByDescending(o => o.PlacedAt).ThenByDescending(o => o.Id)
            .Take(Math.Clamp(take, 1, MaxTake))
            .ToListAsync(ct);
    }

    public void Add(Order order) => db.Orders.Add(order);

    public Task SaveAsync(CancellationToken ct) => db.SaveChangesAsync(ct);
}
