using System.Diagnostics.CodeAnalysis;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Samples.Caching;
using Testcontainers.PostgreSql;

namespace Samples.Tests.Caching;

[Category("Database")]
public sealed class PriceListDatabaseTests
{
    private readonly PostgreSqlContainer _container = new PostgreSqlBuilder("postgres:18-alpine").Build();
    private ServiceProvider _services = null!;

    [OneTimeSetUp]
    [SuppressMessage("ApiDesign", "RS0030", Justification = "The schema of a container this test run created.")]
    public async Task StartDatabase()
    {
        await _container.StartAsync();
        _services = new ServiceCollection().AddLogging()
            .AddPricing(_container.GetConnectionString(), redis: null)
            .BuildServiceProvider(validateScopes: true);
        await using var db = await _services.GetRequiredService<IDbContextFactory<PricingDbContext>>().CreateDbContextAsync();
        await db.Database.EnsureCreatedAsync();
    }

    [OneTimeTearDown]
    public async Task StopDatabase()
    {
        await _services.DisposeAsync();
        await _container.DisposeAsync();
    }

    [Test]
    public async Task Should_ShowTheNewPriceToItsTenantOnly_When_ItIsAddedAfterARead()
    {
        var (tenant, other) = (Guid.CreateVersion7(), Guid.CreateVersion7());
        var prices = _services.GetRequiredService<CachedPriceList>();
        await prices.GetAsync(tenant, CancellationToken.None);

        await using var scope = _services.CreateAsyncScope();
        await scope.ServiceProvider.GetRequiredService<AddPriceHandler>()
            .HandleAsync(new AddPrice(tenant, "SKU-1", "EUR", 200), CancellationToken.None);

        var own = await prices.GetAsync(tenant, CancellationToken.None);
        var others = await prices.GetAsync(other, CancellationToken.None);
        Assert.That(own.Items, Is.EqualTo(new[] { new PriceItem("SKU-1", "EUR", 200) }));
        Assert.That(others.Items, Is.Empty);
    }
}
