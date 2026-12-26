using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Diagnostics;
using Samples.Persistence;

namespace Samples.Tests.Patterns;

public sealed class SavedOrders : SaveChangesInterceptor
{
    private readonly List<Order> _orders = [];

    public IReadOnlyList<Order> Orders => _orders;

    public override ValueTask<InterceptionResult<int>> SavingChangesAsync(
        DbContextEventData eventData, InterceptionResult<int> result, CancellationToken cancellationToken = default)
    {
        cancellationToken.ThrowIfCancellationRequested();
        _orders.AddRange(eventData.Context!.ChangeTracker.Entries<Order>()
            .Where(entry => entry.State == EntityState.Added)
            .Select(entry => entry.Entity));
        return ValueTask.FromResult(InterceptionResult<int>.SuppressWithResult(_orders.Count));
    }
}
