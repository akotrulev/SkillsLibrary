using Microsoft.EntityFrameworkCore;
using Samples.Persistence;
using Samples.Tests.Persistence;

namespace Samples.Tests.Queries;

[Category("Database")]
public sealed class OrderListPlanTests
{
    private static readonly Guid CustomerId = Guid.Parse("00000000-0000-7000-8000-000000000001");

    private readonly OrdersDatabase _database = new();
    private readonly PlanCapture _capture = new();

    [OneTimeSetUp]
    public async Task StartDatabaseWithManyOrders()
    {
        await _database.StartAsync();
        await using var db = _database.NewContext();
        await db.Database.ExecuteSqlRawAsync("""
            INSERT INTO orders (id, customer_id, currency, exchange_rate, total_minor, placed_at, status)
            SELECT gen_random_uuid(),
                   ('00000000-0000-7000-8000-' || lpad((n % 20)::text, 12, '0'))::uuid,
                   'EUR', 1, n, timestamptz '2026-12-01 12:00+00' - n * interval '1 second', 'Pending'
            FROM generate_series(1, 100000) AS n;
            ANALYZE orders;
            """);
    }

    [OneTimeTearDown]
    public async Task StopDatabase() => await _database.DisposeAsync();

    [Test]
    public async Task Should_ReadThePageFromTheIndex_When_TheFirstPageIsListed()
    {
        await using var db = _database.NewContext(options => options.AddInterceptors(_capture));

        await new OrderQueries(db).FirstPageAsync(CustomerId, 20, CancellationToken.None);

        Assert.That(
            _capture.Plans[^1],
            Does.Contain("Index Scan using idx_orders_customer_id_placed_at_id").And.Not.Contain("Sort"));
    }

    [Test]
    public async Task Should_StartAtTheCursor_When_ADeepPageIsListed()
    {
        var last = new OrderCursor(OrderBuilder.Noon.AddSeconds(-80_000), Guid.CreateVersion7(OrderBuilder.Noon));
        await using var db = _database.NewContext(options => options.AddInterceptors(_capture));

        await new OrderQueries(db).NextPageAsync(CustomerId, last, 20, CancellationToken.None);

        Assert.That(
            _capture.Plans[^1],
            Does.Contain("Index Scan using idx_orders_customer_id_placed_at_id")
                .And.Match(@"Index Cond: .*ROW\(placed_at, id\) < ROW\(")
                .And.Not.Contain("Rows Removed by Filter"));
    }
}
