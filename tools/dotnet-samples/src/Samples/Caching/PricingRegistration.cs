using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using StackExchange.Redis;

namespace Samples.Caching;

public static class PricingRegistration
{
    public static IServiceCollection AddPricing(this IServiceCollection services, string database, string? redis)
    {
        services.TryAddSingleton(TimeProvider.System);
        services.AddDbContextFactory<PricingDbContext>(options => options.UseNpgsql(database));
        services.AddSingleton<IPriceListSource, PriceListSource>();
        services.AddSingleton<CachedPriceList>();
        services.AddScoped<AddPriceHandler>();
        return services.AddCaching(redis);
    }

    public static IServiceCollection AddCaching(this IServiceCollection services, string? redis)
    {
        services.AddMetrics();
        services.AddSingleton<CacheMetrics>();
        services.AddHybridCache();
        if (redis is null) return services;

        var connection = ConfigurationOptions.Parse(redis);
        connection.AbortOnConnectFail = false;
        connection.ConnectTimeout = 1000;
        connection.AsyncTimeout = 500;
        connection.BacklogPolicy = BacklogPolicy.FailFast;
        return services.AddStackExchangeRedisCache(options =>
        {
            options.InstanceName = "pricing:";
            options.ConfigurationOptions = connection;
        });
    }
}
