using Microsoft.EntityFrameworkCore.Diagnostics;
using Samples.Caching;

namespace Samples.Tests.Caching;

/// <summary>Reads through the cache before the change is visible, then makes it visible, as a commit does.</summary>
public sealed class SaveDuringARead(Replica replica, PriceListSourceStub source) : SaveChangesInterceptor
{
    public override async ValueTask<InterceptionResult<int>> SavingChangesAsync(
        DbContextEventData eventData, InterceptionResult<int> result, CancellationToken cancellationToken = default)
    {
        var added = eventData.Context!.ChangeTracker.Entries<Price>().Single().Entity;
        await replica.PriceAsync(added.TenantId);
        source.SetPrice(added.TenantId, added.AmountMinor);
        return InterceptionResult<int>.SuppressWithResult(1);
    }
}
