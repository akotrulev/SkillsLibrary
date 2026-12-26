using Microsoft.EntityFrameworkCore;
using Samples.Queries;
using Samples.Tests.Persistence;

namespace Samples.Tests.Queries;

[Category("Database")]
public sealed class BillingPlanTests
{
    private static readonly Guid CustomerId = Guid.Parse("00000000-0000-7000-8000-000000000001");

    private readonly BillingDatabase _database = new();
    private readonly PlanCapture _capture = new();
    private BillingDbContext _db;

    [OneTimeSetUp]
    public async Task StartDatabaseWithManyRows()
    {
        await _database.StartAsync();
        await using var db = await _database.Contexts.CreateDbContextAsync();
        await db.Database.ExecuteSqlRawAsync("""
            INSERT INTO payments (id, customer_id, reference, currency, amount_minor, due_at, status)
            SELECT gen_random_uuid(),
                   ('00000000-0000-7000-8000-' || lpad((n % 20)::text, 12, '0'))::uuid,
                   'ref-' || n, 'EUR', n, timestamptz '2026-12-01 12:00+00' - n * interval '1 second',
                   CASE WHEN n % 100 = 0 THEN 'Pending' ELSE 'Paid' END
            FROM generate_series(1, 100000) AS n;
            INSERT INTO customers (id, email, deleted_at)
            SELECT gen_random_uuid(), n || '@example.com',
                   CASE WHEN n % 100 = 0 THEN timestamptz '2026-12-01 12:00+00' - n * interval '1 minute' END
            FROM generate_series(1, 50000) AS n;
            """);
        await db.Database.ExecuteSqlRawAsync("VACUUM (ANALYZE) payments");
        await db.Database.ExecuteSqlRawAsync("VACUUM (ANALYZE) customers");
    }

    [OneTimeTearDown]
    public async Task StopDatabase() => await _database.DisposeAsync();

    [SetUp]
    public async Task OpenContext() =>
        _db = await _database.NewFactory(options => options.AddInterceptors(_capture)).CreateDbContextAsync();

    [TearDown]
    public async Task CloseContext() => await _db.DisposeAsync();

    [Test]
    public async Task Should_ReadTheIndexOnly_When_ItCoversTheList()
    {
        await _db.Payments.LatestOf(CustomerId, 20).ToListAsync();

        Assert.That(_capture.Plans[^1], Does.Contain("Index Only Scan using idx_payments_customer_id_due_at_id"));
    }

    [Test]
    public async Task Should_UseTheFilteredIndex_When_ThePendingPaymentsAreRead()
    {
        await _db.Payments.PendingDueBy(OrderBuilder.Noon, 20).ToListAsync();

        Assert.That(
            _capture.Plans[^1],
            Does.Contain("Index Scan using idx_payments_pending_due_at_id").And.Not.Contain("Sort"));
    }

    [Test]
    public async Task Should_UseTheUniqueIndex_When_ACustomerIsFoundByEmail()
    {
        await new CustomerQueries(_db).FindByEmailAsync("41@example.com", CancellationToken.None);

        Assert.That(_capture.Plans[^1], Does.Contain("Index Scan using ux_customers_email"));
    }

    [Test]
    public async Task Should_UseTheFilteredIndex_When_DeletedCustomersAreListed()
    {
        await new CustomerQueries(_db).DeletedBeforeAsync(OrderBuilder.Noon, 20, CancellationToken.None);

        Assert.That(
            _capture.Plans[^1],
            Does.Contain("using idx_customers_deleted_at_id").And.Not.Contain("Sort"));
    }
}
