using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Diagnostics;

namespace Samples.Tenancy;

public sealed class TenantGuard(CallerScope scope) : SaveChangesInterceptor
{
    public override InterceptionResult<int> SavingChanges(DbContextEventData eventData, InterceptionResult<int> result)
    {
        RefuseOtherTenants(eventData.Context!);
        return result;
    }

    public override ValueTask<InterceptionResult<int>> SavingChangesAsync(
        DbContextEventData eventData, InterceptionResult<int> result, CancellationToken cancellationToken = default)
    {
        RefuseOtherTenants(eventData.Context!);
        return ValueTask.FromResult(result);
    }

    private void RefuseOtherTenants(DbContext db)
    {
        var written = db.ChangeTracker.Entries<ITenantOwned>()
            .Where(entry => entry.State is EntityState.Added or EntityState.Modified or EntityState.Deleted);
        if (written.Any(entry => entry.Entity.TenantId != scope.Caller.TenantId))
            throw new InvalidOperationException("A row of another tenant was about to be written.");
    }
}
