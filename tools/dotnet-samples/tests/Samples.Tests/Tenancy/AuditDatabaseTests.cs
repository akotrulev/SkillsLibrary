using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Diagnostics;
using Microsoft.Extensions.DependencyInjection;
using Samples.MoneyAndTime;
using Samples.Tenancy;
using Samples.Tests.Persistence;

namespace Samples.Tests.Tenancy;

[Category("Database")]
public sealed class AuditDatabaseTests
{
    private readonly SuppliersDatabase _database = new();
    private Caller _caller;

    [OneTimeSetUp]
    public Task StartDatabase() => _database.StartAsync();

    [OneTimeTearDown]
    public async Task StopDatabase() => await _database.DisposeAsync();

    [SetUp]
    public void NewTenant() => _caller = SuppliersDatabase.NewCaller("auth0|anna");

    [Test]
    public async Task Should_SayWhoWhenAndWhat_When_TermsChange()
    {
        var id = await _database.RegisterAsync(_caller, "Acme");

        await AgreeAsync(id, new SupplierTerms("BG80BNBG96611020345678", 60, Money.OfMinor(250_000, Currency.Of("EUR"))));

        var entry = (await _database.AuditOfAsync(_caller)).Single(a => a.Action == "Modified");
        Assert.That(
            (entry.Actor, entry.At, entry.Subject, entry.SubjectId),
            Is.EqualTo(("auth0|anna", SuppliersDatabase.Noon, "suppliers", id.ToString())));
        Assert.That(entry.Changes, Is.EqualTo(
            """{"PaymentDays": {"new": 60, "old": 30}, "CreditLimit.Minor": {"new": 250000, "old": 100000}}"""));
    }

    [Test]
    public async Task Should_HideTheValue_When_AFieldIsNeverRecorded()
    {
        var id = await _database.RegisterAsync(_caller, "Acme");

        await AgreeAsync(id, new SupplierTerms("DE89370400440532013000", 30, Money.OfMinor(100_000, Currency.Of("EUR"))));

        var changes = (await _database.AuditOfAsync(_caller)).Select(a => a.Changes).ToList();
        Assert.That(changes, Has.One.EqualTo("""{"Iban": "not recorded"}"""));
        Assert.That(changes, Has.None.Contains("BG80BNBG96611020345678"));
    }

    [Test]
    public async Task Should_RecordEveryValue_When_ASupplierIsRegistered()
    {
        var id = await _database.RegisterAsync(_caller, "Acme");

        var changes = (await _database.AuditOfAsync(_caller)).Single().Changes;

        Assert.That(changes, Is.EqualTo($$$"""
            {"Id": {"new": "{{{id}}}", "old": null}, "Iban": "not recorded", "Name": {"new": "Acme", "old": null}, "TenantId": {"new": "{{{_caller.TenantId}}}", "old": null}, "ArchivedAt": {"new": null, "old": null}, "PaymentDays": {"new": 30, "old": null}, "CreditLimit.Minor": {"new": 100000, "old": null}, "CreditLimit.Currency": {"new": "EUR", "old": null}}
            """));
    }

    [Test]
    public async Task Should_KeepTheLastValue_When_ARowIsDeleted()
    {
        await _database.RegisterAsync(_caller, "Acme");
        await using var scope = _database.NewScope(_caller);
        Db(scope).Suppliers.Remove(await Db(scope).Suppliers.SingleAsync());

        await Db(scope).SaveChangesAsync();

        var entry = (await _database.AuditOfAsync(_caller)).Single(a => a.Action == "Deleted");
        Assert.That(entry.Changes, Does.Contain("""{"new": null, "old": "Acme"}"""));
    }

    [Test]
    public async Task Should_KeepNoChange_When_TheAuditRowCannotBeWritten()
    {
        var actorTooLong = _caller with { Actor = new string('a', 256) };

        await Assert.ThrowsAsync<DbUpdateException>(() => _database.RegisterAsync(actorTooLong, "Acme"));

        Assert.That(await SuppliersAsync(), Is.EqualTo(0));
    }

    [Test]
    public async Task Should_KeepNoAuditRow_When_TheChangeCannotBeWritten()
    {
        await _database.RegisterAsync(_caller, "Acme");

        await Assert.ThrowsAsync<DbUpdateException>(() => _database.RegisterAsync(_caller, "Acme"));

        Assert.That(await _database.AuditOfAsync(_caller), Has.Count.EqualTo(1));
    }

    [Test]
    public async Task Should_RecordOnce_When_TheFirstCommitFails()
    {
        var fault = new CommitFault();
        await using var scope = _database.NewScope(_caller, fault);

        await scope.ServiceProvider.GetRequiredService<SupplierWriter>()
            .RegisterAsync(SuppliersDatabase.NewSupplier("Acme"), CancellationToken.None);

        Assert.That(fault.Commits, Is.EqualTo(2));
        Assert.That(await _database.AuditOfAsync(_caller), Has.Count.EqualTo(1));
    }

    [Test]
    public async Task Should_RecordOnce_When_ARefusedSaveIsRepeatedOnTheSameContext()
    {
        await using var scope = _database.NewScope(_caller, new FirstSaveFails());
        Db(scope).Suppliers.Add(Supplier.Register(_caller.TenantId, SuppliersDatabase.NewSupplier("Acme"), SuppliersDatabase.Noon));
        await Assert.ThrowsAsync<TimeoutException>(() => Db(scope).SaveChangesAsync());

        await Db(scope).SaveChangesAsync();

        Assert.That(await _database.AuditOfAsync(_caller), Has.Count.EqualTo(1));
    }

    [Test]
    public async Task Should_Record_When_TheSaveIsSynchronous()
    {
        await using var scope = _database.NewScope(_caller);
        Db(scope).Suppliers.Add(Supplier.Register(_caller.TenantId, SuppliersDatabase.NewSupplier("Acme"), SuppliersDatabase.Noon));

        SaveNow(Db(scope));

        Assert.That(await _database.AuditOfAsync(_caller), Has.Count.EqualTo(1));
    }

    [Test]
    public async Task Should_WriteOneRowForAll_When_ABulkUpdateRuns()
    {
        await _database.RegisterAsync(_caller, "Acme");
        await _database.RegisterAsync(_caller, "Borex");
        await using var scope = _database.NewScope(_caller);

        await scope.ServiceProvider.GetRequiredService<SupplierWriter>().SetPaymentDaysAsync(60, CancellationToken.None);

        var entry = (await _database.AuditOfAsync(_caller)).Single(a => a.Action == "BulkModified");
        Assert.That((entry.Subject, entry.SubjectId), Is.EqualTo(("suppliers", "*")));
        Assert.That(entry.Changes, Is.EqualTo("""{"rows": 2, "PaymentDays": {"new": 60}}"""));
    }

    [Test]
    public async Task Should_ChangeNothing_When_TheAuditRowOfABulkUpdateFails()
    {
        await _database.RegisterAsync(_caller, "Acme");
        await using var scope = _database.NewScope(_caller with { Actor = new string('a', 256) });

        await Assert.ThrowsAsync<DbUpdateException>(() =>
            scope.ServiceProvider.GetRequiredService<SupplierWriter>().SetPaymentDaysAsync(60, CancellationToken.None));

        Assert.That(await Db(scope).Suppliers.AsNoTracking().Select(s => s.PaymentDays).SingleAsync(), Is.EqualTo(30));
    }

    private static SuppliersDbContext Db(AsyncServiceScope scope) => scope.ServiceProvider.GetRequiredService<SuppliersDbContext>();

    private static void SaveNow(SuppliersDbContext db) => db.SaveChanges();

    private async Task AgreeAsync(Guid id, SupplierTerms terms)
    {
        await using var scope = _database.NewScope(_caller);
        await scope.ServiceProvider.GetRequiredService<SupplierWriter>().AgreeAsync(id, terms, CancellationToken.None);
    }

    private async Task<int> SuppliersAsync()
    {
        await using var scope = _database.NewScope(_caller);
        return await Db(scope).Suppliers.CountAsync();
    }

    private sealed class FirstSaveFails : SaveChangesInterceptor
    {
        private bool _failed;

        public override ValueTask<InterceptionResult<int>> SavingChangesAsync(
            DbContextEventData eventData, InterceptionResult<int> result, CancellationToken cancellationToken = default)
        {
            if (_failed) return ValueTask.FromResult(result);
            _failed = true;
            throw new TimeoutException("The first save fails after the audit row was added.");
        }
    }
}
