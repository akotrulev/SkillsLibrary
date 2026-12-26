using System.Diagnostics.CodeAnalysis;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Samples.Queries;
using Testcontainers.PostgreSql;

namespace Samples.Tests.Queries;

public sealed class BillingDatabase : IAsyncDisposable
{
    private readonly PostgreSqlContainer _container = new PostgreSqlBuilder("postgres:18-alpine").Build();

    public IDbContextFactory<BillingDbContext> Contexts { get; private set; } = null!;

    [SuppressMessage("ApiDesign", "RS0030", Justification = "The schema of a container this test run created.")]
    public async Task StartAsync()
    {
        await _container.StartAsync();
        Contexts = NewFactory();
        await using var db = await Contexts.CreateDbContextAsync();
        await db.Database.EnsureCreatedAsync();
    }

    public IDbContextFactory<BillingDbContext> NewFactory(Action<DbContextOptionsBuilder>? configure = null)
    {
        var services = new ServiceCollection().AddBillingPersistence(_container.GetConnectionString());
        if (configure is not null) services.ConfigureDbContext<BillingDbContext>(configure);
        return services.BuildServiceProvider().GetRequiredService<IDbContextFactory<BillingDbContext>>();
    }

    public async Task SaveAsync(params object[] entities)
    {
        await using var db = await Contexts.CreateDbContextAsync();
        db.AddRange(entities);
        await db.SaveChangesAsync();
    }

    public ValueTask DisposeAsync() => _container.DisposeAsync();
}
