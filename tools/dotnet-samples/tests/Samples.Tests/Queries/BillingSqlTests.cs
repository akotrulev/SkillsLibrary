using Microsoft.EntityFrameworkCore;
using Samples.Queries;
using Samples.Tests.Persistence;

namespace Samples.Tests.Queries;

public sealed class BillingSqlTests
{
    private BillingDbContext _db;

    [SetUp]
    public void OpenOfflineContext() =>
        _db = new BillingDbContext(new DbContextOptionsBuilder<BillingDbContext>().UseNpgsql("Host=unused").Options);

    [TearDown]
    public void CloseContext() => _db.Dispose();

    [TestCase("CREATE UNIQUE INDEX ux_payments_reference ON payments (reference);")]
    [TestCase("CREATE INDEX idx_payments_customer_id_due_at_id ON payments (customer_id, due_at DESC, id DESC) INCLUDE (amount_minor, currency);")]
    [TestCase("CREATE INDEX CONCURRENTLY idx_payments_pending_due_at_id ON payments (due_at, id) WHERE status = 'Pending';")]
    [TestCase("CREATE UNIQUE INDEX ux_customers_email ON customers (email) WHERE deleted_at IS NULL;")]
    public void Should_CreateTheIndex_When_ItIsConfigured(string statement) =>
        Assert.That(_db.Database.GenerateCreateScript(), Does.Contain(statement));

    [Test]
    public void Should_WriteTheStatusAsAConstant_When_ThePendingPaymentsAreRead() =>
        Assert.That(
            _db.Payments.PendingDueBy(OrderBuilder.Noon, 20).ToQueryString(),
            Does.Contain("WHERE p.status = 'Pending' AND p.due_at <= @dueBy"));

    [Test]
    public void Should_CarryItsTag_When_ThePendingPaymentsAreRead() =>
        Assert.That(
            _db.Payments.PendingDueBy(OrderBuilder.Noon, 20).ToQueryString(),
            Does.Contain("-- Payments pending and due"));

    [Test]
    public void Should_SendTheValueAsAParameter_When_TheSqlIsRaw()
    {
        var sql = new PaymentReport(_db).PerDay(Guid.CreateVersion7(), "x' OR 'a'='a", OrderBuilder.Noon).ToQueryString();

        Assert.That(sql, Does.Contain("customer_id = @p0 AND currency = @p1 AND due_at >= @p2"));
    }
}
