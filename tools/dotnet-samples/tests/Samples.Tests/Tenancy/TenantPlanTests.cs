using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Samples.Tenancy;
using Samples.Tests.Queries;

namespace Samples.Tests.Tenancy;

[Category("Database")]
public sealed class TenantPlanTests
{
    private static readonly Caller Caller = new(Guid.Parse("00000000-0000-7000-8000-000000000001"), "auth0|anna");

    private readonly SuppliersDatabase _database = new();
    private readonly PlanCapture _capture = new();

    [OneTimeSetUp]
    public async Task StartDatabaseWithManyRows()
    {
        await _database.StartAsync();
        await using var scope = _database.NewScope(Caller);
        var db = scope.ServiceProvider.GetRequiredService<SuppliersDbContext>();
        await db.Database.ExecuteSqlRawAsync("""
            INSERT INTO suppliers (id, tenant_id, name, iban, payment_days, credit_limit_minor, credit_limit_currency)
            SELECT gen_random_uuid(),
                   ('00000000-0000-7000-8000-' || lpad((n % 100)::text, 12, '0'))::uuid,
                   'supplier-' || n, '', 30, 0, 'EUR'
            FROM generate_series(1, 50000) AS n;
            """);
        await db.Database.ExecuteSqlRawAsync("VACUUM (ANALYZE) suppliers");
    }

    [OneTimeTearDown]
    public async Task StopDatabase() => await _database.DisposeAsync();

    [Test]
    public async Task Should_StartAtTheTenantInTheIndex_When_SuppliersAreListed()
    {
        await using var scope = _database.NewScope(Caller, _capture);

        await scope.ServiceProvider.GetRequiredService<SupplierQueries>().ListAsync(20, CancellationToken.None);

        Assert.That(
            _capture.Plans[^1],
            Does.Contain("Index Scan using ux_suppliers_tenant_id_name").And.Contain("Index Cond: (tenant_id =").And.Not.Contain("Sort"));
    }
}
