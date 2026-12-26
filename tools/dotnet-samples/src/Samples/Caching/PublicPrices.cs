using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.OutputCaching;
using Microsoft.AspNetCore.Routing;
using Microsoft.Extensions.DependencyInjection;

namespace Samples.Caching;

public static class PublicPrices
{
    private const string Tag = "public-prices";

    public static IServiceCollection AddPublicPrices(this IServiceCollection services) =>
        services.AddOutputCache(options => options.AddPolicy(Tag, policy => policy
            .Expire(TimeSpan.FromSeconds(60))
            .SetVaryByQuery("currency")
            .Tag(Tag)));

    public static IEndpointConventionBuilder MapPublicPrices(
        this IEndpointRouteBuilder routes, Func<string, CancellationToken, Task<PriceList>> load) =>
        routes.MapGet("/public-prices", async (string currency, CancellationToken ct) =>
            TypedResults.Ok(await load(currency, ct))).CacheOutput(Tag);

    public static ValueTask ForgetPublicPricesAsync(this IOutputCacheStore store) =>
        store.EvictByTagAsync(Tag, CancellationToken.None);
}
