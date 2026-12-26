namespace Samples.Patterns;

public interface IPriceCatalog
{
    Task<long?> FindPriceMinorAsync(Guid productId, CancellationToken ct);

    Task ChangePriceAsync(Guid productId, long priceMinor, CancellationToken ct);
}
