using Microsoft.EntityFrameworkCore;

namespace Samples.Tenancy;

public sealed class SupplierQueries(SuppliersDbContext db)
{
    public async Task<IReadOnlyList<SupplierItem>> ListAsync(int take, CancellationToken ct) =>
        await db.Suppliers.AsNoTracking()
            .OrderBy(s => s.Name)
            .Take(Math.Clamp(take, 1, 100))
            .Select(s => new SupplierItem(s.Id, s.Name, s.PaymentDays))
            .ToListAsync(ct);
}
