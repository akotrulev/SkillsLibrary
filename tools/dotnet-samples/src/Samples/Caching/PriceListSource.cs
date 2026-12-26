using Microsoft.EntityFrameworkCore;

namespace Samples.Caching;

public sealed class PriceListSource(IDbContextFactory<PricingDbContext> contexts) : IPriceListSource
{
    private const int MaxItems = 1000;

    public async Task<PriceList> LoadAsync(Guid tenantId, CancellationToken ct)
    {
        await using var db = await contexts.CreateDbContextAsync(ct);
        return new PriceList(await db.Prices.AsNoTracking()
            .Where(p => p.TenantId == tenantId)
            .OrderBy(p => p.Sku)
            .Take(MaxItems)
            .Select(p => new PriceItem(p.Sku, p.Currency, p.AmountMinor))
            .ToListAsync(ct));
    }
}
