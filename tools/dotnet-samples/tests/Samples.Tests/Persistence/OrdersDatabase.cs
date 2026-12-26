using System.Diagnostics.CodeAnalysis;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Samples.Persistence;
using Testcontainers.PostgreSql;

namespace Samples.Tests.Persistence;

public sealed class OrdersDatabase : IAsyncDisposable
{
    private readonly PostgreSqlContainer _container = new PostgreSqlBuilder("postgres:18-alpine").Build();

    [SuppressMessage("ApiDesign", "RS0030", Justification = "The schema of a container this test run created.")]
    public async Task StartAsync()
    {
        await _container.StartAsync();
        await using var db = NewContext();
        await db.Database.EnsureCreatedAsync();
    }

    public OrdersDbContext NewContext(Action<DbContextOptionsBuilder>? configure = null)
    {
        var services = new ServiceCollection().AddOrdersPersistence(_container.GetConnectionString());
        if (configure is not null) services.ConfigureDbContext<OrdersDbContext>(configure);
        return services.BuildServiceProvider().GetRequiredService<OrdersDbContext>();
    }

    public async Task<Order> PlaceAsync(Order order)
    {
        await using var db = NewContext();
        db.Orders.Add(order);
        await db.SaveChangesAsync();
        return order;
    }

    public async Task<Order> ReadAsync(Guid id)
    {
        await using var db = NewContext();
        return await db.Orders.AsNoTracking().SingleAsync(o => o.Id == id);
    }

    public ValueTask DisposeAsync() => _container.DisposeAsync();
}
