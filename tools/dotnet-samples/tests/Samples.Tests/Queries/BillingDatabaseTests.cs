using System.Data;
using Microsoft.EntityFrameworkCore;
using Npgsql;
using Samples.Queries;
using Samples.Tests.Persistence;

namespace Samples.Tests.Queries;

[Category("Database")]
public sealed class BillingDatabaseTests
{
    private readonly BillingDatabase _database = new();

    [OneTimeSetUp]
    public Task StartDatabase() => _database.StartAsync();

    [OneTimeTearDown]
    public async Task StopDatabase() => await _database.DisposeAsync();

    [Test]
    public async Task Should_SendOneStatementPerCollection_When_TheQueryIsSplit()
    {
        var customer = Customer.Register("split@example.com", ["Sofia", "Varna"], ["111", "222"], OrderBuilder.Noon);
        await _database.SaveAsync(customer);
        var counter = new CommandCounter();
        await using var db = await _database.NewFactory(o => o.AddInterceptors(counter)).CreateDbContextAsync();

        var card = await new CustomerQueries(db).CardAsync(customer.Id, CancellationToken.None);

        Assert.Multiple(() =>
        {
            Assert.That(counter.Commands, Is.EqualTo(3));
            Assert.That(card!.Cities, Is.EquivalentTo(new[] { "Sofia", "Varna" }));
            Assert.That(card.Phones, Is.EquivalentTo(new[] { "111", "222" }));
        });
    }

    [Test]
    public async Task Should_NotFindTheCustomer_When_ItIsDeleted()
    {
        await _database.SaveAsync(DeletedCustomer("gone@example.com", OrderBuilder.Noon));
        await using var db = await _database.Contexts.CreateDbContextAsync();

        var found = await new CustomerQueries(db).FindByEmailAsync("gone@example.com", CancellationToken.None);

        Assert.That(found, Is.Null);
    }

    [Test]
    public async Task Should_ListTheDeletedCustomer_When_TheFilterIsIgnored()
    {
        var deletedAt = OrderBuilder.Noon.AddYears(-5);
        var deleted = DeletedCustomer("old@example.com", deletedAt);
        await _database.SaveAsync(deleted, Customer.Register("kept@example.com", [], [], OrderBuilder.Noon));
        await using var db = await _database.Contexts.CreateDbContextAsync();

        var ids = await new CustomerQueries(db).DeletedBeforeAsync(deletedAt.AddDays(1), 10, CancellationToken.None);

        Assert.That(ids, Is.EqualTo(new[] { deleted.Id }));
    }

    [Test]
    public async Task Should_AcceptTheEmailAgain_When_ItsCustomerWasDeleted()
    {
        await _database.SaveAsync(DeletedCustomer("again@example.com", OrderBuilder.Noon));
        var second = Customer.Register("again@example.com", [], [], OrderBuilder.Noon);

        await _database.SaveAsync(second);

        await using var db = await _database.Contexts.CreateDbContextAsync();
        var found = await new CustomerQueries(db).FindByEmailAsync("again@example.com", CancellationToken.None);
        Assert.That(found, Is.EqualTo(second.Id));
    }

    [Test]
    public async Task Should_StoreEveryRow_When_PaymentsAreCopied()
    {
        var customerId = Guid.CreateVersion7();
        var payment = new PaymentBuilder().ForCustomer(customerId).Of(995, "USD").Paid().Build();

        var stored = await new PaymentImport(_database.Contexts).LoadAsync(
            [payment, new PaymentBuilder().ForCustomer(customerId).Build()], CancellationToken.None);

        await using var db = await _database.Contexts.CreateDbContextAsync();
        var read = await db.Payments.AsNoTracking().SingleAsync(p => p.Id == payment.Id);
        Assert.Multiple(() =>
        {
            Assert.That(stored, Is.EqualTo(2));
            Assert.That(
                (read.CustomerId, read.Reference, read.Currency, read.AmountMinor, read.DueAt, read.Status),
                Is.EqualTo((customerId, payment.Reference, "USD", 995L, OrderBuilder.Noon, PaymentStatus.Paid)));
        });
    }

    [Test]
    public async Task Should_StoreNoRow_When_OneCopiedRowBreaksAConstraint()
    {
        var customerId = Guid.CreateVersion7();
        var payments = new[]
        {
            new PaymentBuilder().ForCustomer(customerId).WithReference("twice").Build(),
            new PaymentBuilder().ForCustomer(customerId).WithReference("twice").Build(),
        };

        var error = await Assert.ThrowsAsync<PostgresException>(() =>
            new PaymentImport(_database.Contexts).LoadAsync(payments, CancellationToken.None));

        await using var db = await _database.Contexts.CreateDbContextAsync();
        var stored = await db.Payments.CountAsync(p => p.CustomerId == customerId);
        Assert.That((error!.ConstraintName, stored), Is.EqualTo(("ux_payments_reference", 0)));
    }

    [Test]
    public async Task Should_ReadWhileItWrites_When_TheContextDoesNotRetry()
    {
        var customerId = await SaveTwoPaymentsAsync();
        await using var db = await _database.Contexts.CreateDbContextAsync();
        await using var output = new ConnectionStateWriter((NpgsqlConnection)db.Database.GetDbConnection());

        var written = await ExportAsync(db, customerId, output);

        Assert.That((written, output.States[0]), Is.EqualTo((2, ConnectionState.Open | ConnectionState.Fetching)));
    }

    [Test]
    public async Task Should_ReadEverythingFirst_When_TheContextRetries()
    {
        var customerId = await SaveTwoPaymentsAsync();
        var retrying = _database.NewFactory(o => o.UseNpgsql(npgsql => npgsql.EnableRetryOnFailure()));
        await using var db = await retrying.CreateDbContextAsync();
        await using var output = new ConnectionStateWriter((NpgsqlConnection)db.Database.GetDbConnection());

        var written = await ExportAsync(db, customerId, output);

        Assert.That((written, output.States[0]), Is.EqualTo((2, ConnectionState.Open)));
    }

    [Test]
    public async Task Should_AddUpTheDays_When_TheReportIsRead()
    {
        var customerId = Guid.CreateVersion7();
        await _database.SaveAsync(
            new PaymentBuilder().ForCustomer(customerId).Of(1000).Build(),
            new PaymentBuilder().ForCustomer(customerId).Of(250).Build(),
            new PaymentBuilder().ForCustomer(customerId).Of(400).DueAt(OrderBuilder.Noon.AddDays(1)).Build(),
            new PaymentBuilder().ForCustomer(customerId).Of(9999, "USD").Build());
        await using var db = await _database.Contexts.CreateDbContextAsync();

        var days = await new PaymentReport(db)
            .PerDay(customerId, "EUR", OrderBuilder.Noon.AddDays(-1)).ToListAsync();

        Assert.That(days, Is.EqualTo(new[]
        {
            new DailyTotal(new DateOnly(2026, 12, 1), 1250, 1250),
            new DailyTotal(new DateOnly(2026, 12, 2), 400, 1650),
        }));
    }

    [Test]
    public async Task Should_CountBothStates_When_TheQueriesRunSideBySide()
    {
        var customerId = Guid.CreateVersion7();
        await _database.SaveAsync(
            new PaymentBuilder().ForCustomer(customerId).Build(),
            new PaymentBuilder().ForCustomer(customerId).Build(),
            new PaymentBuilder().ForCustomer(customerId).Paid().Build());

        var counts = await new PaymentDashboard(_database.Contexts).CountAsync(customerId, CancellationToken.None);

        Assert.That(counts, Is.EqualTo(new PaymentCounts(2, 1)));
    }

    private static Customer DeletedCustomer(string email, DateTimeOffset deletedAt)
    {
        var customer = Customer.Register(email, [], [], OrderBuilder.Noon);
        customer.Delete(deletedAt);
        return customer;
    }

    private static Task<int> ExportAsync(BillingDbContext db, Guid customerId, TextWriter output) =>
        new PaymentExport(db).WriteAsync(
            customerId, OrderBuilder.Noon.AddDays(-1), OrderBuilder.Noon.AddDays(1), output, CancellationToken.None);

    private async Task<Guid> SaveTwoPaymentsAsync()
    {
        var customerId = Guid.CreateVersion7();
        await _database.SaveAsync(
            new PaymentBuilder().ForCustomer(customerId).Build(),
            new PaymentBuilder().ForCustomer(customerId).Build());
        return customerId;
    }
}
