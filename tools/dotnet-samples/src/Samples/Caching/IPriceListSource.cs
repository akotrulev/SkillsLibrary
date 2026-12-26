namespace Samples.Caching;

public interface IPriceListSource
{
    Task<PriceList> LoadAsync(Guid tenantId, CancellationToken ct);
}
