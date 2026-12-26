namespace Samples.Caching;

public sealed class AddPriceHandler(PricingDbContext db, CachedPriceList prices, TimeProvider clock)
{
    public async Task HandleAsync(AddPrice command, CancellationToken ct)
    {
        db.Prices.Add(new Price
        {
            Id = Guid.CreateVersion7(clock.GetUtcNow()),
            TenantId = command.TenantId,
            Sku = command.Sku,
            Currency = command.Currency,
            AmountMinor = command.AmountMinor,
        });
        await db.SaveChangesAsync(ct);
        await prices.ForgetAsync(command.TenantId);
    }
}
