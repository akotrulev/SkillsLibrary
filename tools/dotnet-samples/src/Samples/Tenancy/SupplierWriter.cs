using System.Text.Json;
using Microsoft.EntityFrameworkCore;

namespace Samples.Tenancy;

public sealed class SupplierWriter(SuppliersDbContext db, CallerScope scope, TimeProvider clock)
{
    public async Task<Guid> RegisterAsync(NewSupplier command, CancellationToken ct)
    {
        var supplier = Supplier.Register(scope.Caller.TenantId, command, clock.GetUtcNow());
        db.Suppliers.Add(supplier);
        await db.SaveChangesAsync(ct);
        return supplier.Id;
    }

    public async Task<bool> AgreeAsync(Guid id, SupplierTerms terms, CancellationToken ct)
    {
        var supplier = await db.Suppliers.SingleOrDefaultAsync(s => s.Id == id, ct);
        if (supplier is null) return false;

        supplier.Agree(terms);
        await db.SaveChangesAsync(ct);
        return true;
    }

    public async Task<bool> ArchiveAsync(Guid id, CancellationToken ct)
    {
        var supplier = await db.Suppliers.SingleOrDefaultAsync(s => s.Id == id, ct);
        if (supplier is null) return false;

        supplier.Archive(clock.GetUtcNow());
        await db.SaveChangesAsync(ct);
        return true;
    }

    public async Task<int> SetPaymentDaysAsync(int days, CancellationToken ct)
    {
        var strategy = db.Database.CreateExecutionStrategy();
        return await strategy.ExecuteAsync(async token =>
        {
            db.ChangeTracker.Clear();
            await using var transaction = await db.Database.BeginTransactionAsync(token);
            var changed = await db.Suppliers
                .Where(s => s.PaymentDays != days)
                .ExecuteUpdateAsync(set => set.SetProperty(s => s.PaymentDays, days), token);
            if (changed == 0) return 0;

            db.Audit.Add(AuditEntry.Of(
                scope.Caller, clock.GetUtcNow(), "BulkModified", "suppliers", "*",
                JsonSerializer.Serialize(new { PaymentDays = new { @new = days }, rows = changed })));
            await db.SaveChangesAsync(token);
            await transaction.CommitAsync(token);
            return changed;
        }, ct);
    }
}
