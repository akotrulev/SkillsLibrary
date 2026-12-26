using Microsoft.Extensions.Caching.Distributed;
using Microsoft.Extensions.Caching.Hybrid;
using Microsoft.Extensions.Caching.Memory;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Samples.Caching;

namespace Samples.Tests.Caching;

public sealed class Replica : IDisposable
{
    private readonly ServiceProvider _services;

    public Replica(IPriceListSource source, TimeProvider time, IDistributedCache? shared = null, string? redis = null)
    {
        var services = new ServiceCollection()
            .AddFakeLogging()
            .AddSingleton(time)
            .AddPricing("Host=unused", redis)
            .Replace(ServiceDescriptor.Singleton(source))
            .Configure<MemoryCacheOptions>(options => options.Clock = new CacheClock(time));
        if (shared is not null) services.AddSingleton(shared);
        _services = services.BuildServiceProvider(validateScopes: true);
    }

    public CachedPriceList Prices => _services.GetRequiredService<CachedPriceList>();
    public HybridCache Cache => _services.GetRequiredService<HybridCache>();
    public IServiceProvider Services => _services;

    public async Task<long> PriceAsync(Guid tenantId) =>
        (await Prices.GetAsync(tenantId, CancellationToken.None)).Items.Single().AmountMinor;

    public void Dispose() => _services.Dispose();
}
