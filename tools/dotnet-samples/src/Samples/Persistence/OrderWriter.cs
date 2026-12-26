using Microsoft.EntityFrameworkCore;

namespace Samples.Persistence;

public sealed class OrderWriter(OrdersDbContext db)
{
    public async Task<CancelOrderResult> CancelAsync(Guid id, CancellationToken ct)
    {
        var order = await db.Orders.FirstOrDefaultAsync(o => o.Id == id, ct);
        if (order is null) return CancelOrderResult.NotFound;
        if (!order.TryCancel()) return CancelOrderResult.NotPending;

        try
        {
            await db.SaveChangesAsync(ct);
            return CancelOrderResult.Cancelled;
        }
        catch (DbUpdateConcurrencyException)
        {
            return CancelOrderResult.Conflict;
        }
    }

    public async Task<bool> CancelVersionAsync(Guid id, uint version, CancellationToken ct)
    {
        var cancelled = await db.Orders
            .Where(o => o.Id == id && o.Version == version && o.Status == OrderStatus.Pending)
            .ExecuteUpdateAsync(set => set.SetProperty(o => o.Status, OrderStatus.Cancelled), ct);
        return cancelled == 1;
    }

    public async Task<bool> ReplaceAsync(Guid id, uint version, Order replacement, CancellationToken ct)
    {
        var strategy = db.Database.CreateExecutionStrategy();
        return await strategy.ExecuteAsync(async token =>
        {
            db.ChangeTracker.Clear();
            await using var transaction = await db.Database.BeginTransactionAsync(token);
            if (!await CancelVersionAsync(id, version, token)) return false;

            db.Orders.Add(replacement);
            await db.SaveChangesAsync(token);
            await transaction.CommitAsync(token);
            return true;
        }, ct);
    }
}
