using Microsoft.EntityFrameworkCore;

namespace Samples.Queries;

public sealed class CustomerQueries(BillingDbContext db)
{
    public async Task<CustomerCard?> CardAsync(Guid id, CancellationToken ct) =>
        await db.Customers.AsNoTracking().AsSplitQuery()
            .Where(c => c.Id == id)
            .Select(c => new CustomerCard(
                c.Email,
                c.Addresses.Select(a => a.City).ToList(),
                c.Contacts.Select(p => p.Phone).ToList()))
            .SingleOrDefaultAsync(ct);

    public async Task<Guid?> FindByEmailAsync(string email, CancellationToken ct) =>
        await db.Customers.Where(c => c.Email == email).Select(c => (Guid?)c.Id).SingleOrDefaultAsync(ct);

    public async Task<IReadOnlyList<Guid>> DeletedBeforeAsync(DateTimeOffset before, int take, CancellationToken ct) =>
        await db.Customers.IgnoreQueryFilters([BillingFilters.NotDeleted])
            .Where(c => c.DeletedAt < before)
            .OrderBy(c => c.DeletedAt).ThenBy(c => c.Id)
            .Take(Math.Clamp(take, 1, 500))
            .Select(c => c.Id)
            .ToListAsync(ct);
}
