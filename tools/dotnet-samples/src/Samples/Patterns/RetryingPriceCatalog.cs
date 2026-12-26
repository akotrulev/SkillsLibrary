using Microsoft.Extensions.DependencyInjection;
using Polly;

namespace Samples.Patterns;

public sealed class RetryingPriceCatalog(
    IPriceCatalog inner, [FromKeyedServices("price-reads")] ResiliencePipeline retry) : IPriceCatalog
{
    public async Task<long?> FindPriceMinorAsync(Guid productId, CancellationToken ct) =>
        await retry.ExecuteAsync(async token => await inner.FindPriceMinorAsync(productId, token), ct);

    public Task ChangePriceAsync(Guid productId, long priceMinor, CancellationToken ct) =>
        inner.ChangePriceAsync(productId, priceMinor, ct);
}
