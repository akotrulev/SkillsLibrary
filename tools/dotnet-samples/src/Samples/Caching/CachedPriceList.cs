using Microsoft.Extensions.Caching.Hybrid;
using Microsoft.Extensions.Logging;
using StackExchange.Redis;

namespace Samples.Caching;

/// <summary>
/// Prices for display: up to 30 seconds old on another replica, and never older than 5 minutes.
/// An order reads its price from the database.
/// </summary>
public sealed class CachedPriceList(
    IPriceListSource source, HybridCache cache, CacheMetrics metrics, ILogger<CachedPriceList> logger)
{
    private static readonly HybridCacheEntryOptions Lifetime = new()
    {
        Expiration = TimeSpan.FromMinutes(5),
        LocalCacheExpiration = TimeSpan.FromSeconds(30),
    };

    public async Task<PriceList> GetAsync(Guid tenantId, CancellationToken ct)
    {
        metrics.Read("price-list");
        return await cache.GetOrCreateAsync(
            Key(tenantId),
            async token =>
            {
                metrics.Filled("price-list");
                return await source.LoadAsync(tenantId, token);
            },
            Lifetime,
            cancellationToken: ct);
    }

    public async Task ForgetAsync(Guid tenantId)
    {
        try
        {
            await cache.RemoveAsync(Key(tenantId), CancellationToken.None);
        }
        catch (Exception ex) when (ex is RedisException or TimeoutException)
        {
            logger.LogWarning(ex, "The price list of tenant {TenantId} may stay cached until it expires", tenantId);
        }
    }

    private static string Key(Guid tenantId) => $"v1:tenant:{tenantId}:price-list";
}
