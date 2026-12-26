using Microsoft.Extensions.DependencyInjection;
using Polly;
using Polly.Retry;

namespace Samples.Patterns;

public static class PriceCatalogRegistration
{
    public static IServiceCollection AddPriceCatalog<TCatalog>(this IServiceCollection services)
        where TCatalog : class, IPriceCatalog
    {
        services.AddResiliencePipeline("price-reads", pipeline => pipeline.AddRetry(new RetryStrategyOptions
        {
            ShouldHandle = new PredicateBuilder().Handle<TimeoutException>(),
            MaxRetryAttempts = 2,
            Delay = TimeSpan.FromMilliseconds(100),
            BackoffType = DelayBackoffType.Exponential,
            UseJitter = true,
        }));
        services.AddScoped<TCatalog>();
        services.AddScoped<IPriceCatalog>(provider =>
            ActivatorUtilities.CreateInstance<RetryingPriceCatalog>(provider, provider.GetRequiredService<TCatalog>()));
        return services;
    }
}
