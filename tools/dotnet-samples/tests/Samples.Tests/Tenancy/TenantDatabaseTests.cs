using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Npgsql;
using Samples.Tenancy;

namespace Samples.Tests.Tenancy;

[Category("Database")]
public sealed class TenantDatabaseTests
{
    private readonly SuppliersDatabase _database = new();
    private Caller _anna;
    private Caller _boris;
    private Guid _ofBoris;

    [OneTimeSetUp]
    public Task StartDatabase() => _database.StartAsync();

    [OneTimeTearDown]
    public async Task StopDatabase() => await _database.DisposeAsync();

    [SetUp]
    public async Task GiveEachTenantASupplier()
    {
        (_anna, _boris) = (SuppliersDatabase.NewCaller(), SuppliersDatabase.NewCaller());
        await _database.RegisterAsync(_anna, "Acme");
        _ofBoris = await _database.RegisterAsync(_boris, "Borex");
    }

    [Test]
    public async Task Should_ShowOnlyTheOwnRows_When_ATenantReads()
    {
        await using var scope = _database.NewScope(_anna);

        var suppliers = await scope.ServiceProvider.GetRequiredService<SupplierQueries>().ListAsync(100, CancellationToken.None);

        Assert.That(suppliers.Select(s => s.Name), Is.EqualTo(new[] { "Acme" }));
    }

    [Test]
    public async Task Should_ServeEachTenant_When_BothUseTheSameModel()
    {
        await using var services = _database.NewServices();

        var names = new[] { await NamesAsync(services, _anna), await NamesAsync(services, _boris) };

        Assert.That(names, Is.EqualTo(new[] { "Acme", "Borex" }));
    }

    [Test]
    public async Task Should_NotFindTheRow_When_ItsIdBelongsToAnotherTenant()
    {
        await using var scope = _database.NewScope(_anna);

        var archived = await scope.ServiceProvider.GetRequiredService<SupplierWriter>().ArchiveAsync(_ofBoris, CancellationToken.None);

        Assert.That(archived, Is.False);
    }

    [Test]
    public async Task Should_KeepTheTenantFilter_When_AnotherFilterIsIgnoredByName()
    {
        await using var scope = _database.NewScope(_anna);

        var names = await Db(scope).Suppliers.IgnoreQueryFilters([SupplierFilters.NotArchived]).Select(s => s.Name).ToListAsync();

        Assert.That(names, Is.EqualTo(new[] { "Acme" }));
    }

    [Test]
    public async Task Should_ChangeOnlyTheOwnRows_When_ABulkUpdateRuns()
    {
        await using var scope = _database.NewScope(_anna);

        var changed = await scope.ServiceProvider.GetRequiredService<SupplierWriter>().SetPaymentDaysAsync(60, CancellationToken.None);

        Assert.That(changed, Is.EqualTo(1));
        Assert.That(await PaymentDaysAsync(_boris), Is.EqualTo(30));
    }

    [Test]
    public async Task Should_LeaveTheRowAlone_When_AnEntityIsBuiltWithTheIdOfAnotherTenant()
    {
        await using var scope = _database.NewScope(_anna);
        var forged = Db(scope).Entry(
            Supplier.Register(_anna.TenantId, SuppliersDatabase.NewSupplier("Taken"), SuppliersDatabase.Noon));
        forged.Property(s => s.Id).CurrentValue = _ofBoris;
        forged.Property(s => s.Version).CurrentValue = await VersionAsync(_boris);
        forged.State = EntityState.Modified;

        await Assert.ThrowsAsync<DbUpdateConcurrencyException>(() => Db(scope).SaveChangesAsync());

        await using var services = _database.NewServices();
        Assert.That(await NamesAsync(services, _boris), Is.EqualTo("Borex"));
    }

    [Test]
    public async Task Should_Fail_When_NobodySaidForWhichTenant()
    {
        await using var scope = _database.NewScope(null);

        var refused = await Assert.ThrowsAsync<InvalidOperationException>(() => Db(scope).Suppliers.ToListAsync());

        Assert.That(refused!.Message, Is.EqualTo("Nobody said for which tenant this scope works."));
    }

    [Test]
    public async Task Should_WorkForTheTenantOfTheMessage_When_AJobRuns()
    {
        await using var services = _database.NewServices();

        await services.GetRequiredService<SupplierArchiving>()
            .HandleAsync(new SupplierClosed(_boris.TenantId, _ofBoris), CancellationToken.None);

        Assert.That(await NamesAsync(services, _boris), Is.Empty);
        Assert.That(
            (await _database.AuditOfAsync(_boris)).Select(a => (a.Action, a.Actor)),
            Is.EquivalentTo(new[] { ("Added", "auth0|anna"), ("Modified", "job:supplier-archiving") }));
    }

    [Test]
    public async Task Should_ShowOnlyTheOwnRows_When_TheQueryForgetsEveryFilter()
    {
        await using var scope = _database.NewRestrictedScope(_anna);

        var names = await Db(scope).Suppliers.IgnoreQueryFilters().Select(s => s.Name).ToListAsync();

        Assert.That(names, Is.EqualTo(new[] { "Acme" }));
    }

    [Test]
    public async Task Should_LetTheOwnRowIn_When_RowSecurityIsOn()
    {
        await using var scope = _database.NewRestrictedScope(_anna);

        await scope.ServiceProvider.GetRequiredService<SupplierWriter>()
            .RegisterAsync(SuppliersDatabase.NewSupplier("Second"), CancellationToken.None);

        Assert.That(await Db(scope).Suppliers.CountAsync(), Is.EqualTo(2));
    }

    [Test]
    public async Task Should_RefuseTheRow_When_RawSqlWritesForAnotherTenant()
    {
        await using var scope = _database.NewRestrictedScope(_anna);

        var refused = await Assert.ThrowsAsync<PostgresException>(() => Db(scope).Database.ExecuteSqlAsync($"""
            INSERT INTO suppliers (id, tenant_id, name, iban, payment_days, credit_limit_minor, credit_limit_currency)
            VALUES (gen_random_uuid(), {_boris.TenantId}, 'Planted', '', 30, 0, 'EUR')
            """));

        Assert.That(refused!.SqlState, Is.EqualTo(PostgresErrorCodes.InsufficientPrivilege));
    }

    [Test]
    public async Task Should_RefuseTheChange_When_TheApplicationRewritesTheAuditLog()
    {
        await using var scope = _database.NewRestrictedScope(_anna);

        var refused = await Assert.ThrowsAsync<PostgresException>(() => Db(scope).Audit.ExecuteDeleteAsync());

        Assert.That(refused!.SqlState, Is.EqualTo(PostgresErrorCodes.InsufficientPrivilege));
    }

    [Test]
    public async Task Should_RefuseToRead_When_TheConnectionNeverHadATenant()
    {
        await using var scope = _database.NewRestrictedScope(null);

        var refused = await Assert.ThrowsAsync<PostgresException>(() => RawNamesAsync(Db(scope)));

        Assert.That(refused!.SqlState, Is.EqualTo(PostgresErrorCodes.UndefinedObject));
    }

    [Test]
    public async Task Should_RefuseToRead_When_ThePoolGivesAConnectionThatServedATenant()
    {
        await using (var earlier = _database.NewRestrictedScope(_anna))
            Assert.That(await RawNamesAsync(Db(earlier)), Is.EqualTo(new[] { "Acme" }));
        await using var scope = _database.NewRestrictedScope(null);

        var refused = await Assert.ThrowsAsync<PostgresException>(() => RawNamesAsync(Db(scope)));

        Assert.That(refused!.SqlState, Is.EqualTo(PostgresErrorCodes.InvalidTextRepresentation));
    }

    private static Task<List<string>> RawNamesAsync(SuppliersDbContext db) =>
        db.Database.SqlQuery<string>($"SELECT name AS \"Value\" FROM suppliers").ToListAsync();

    private static SuppliersDbContext Db(AsyncServiceScope scope) => scope.ServiceProvider.GetRequiredService<SuppliersDbContext>();

    private static async Task<string> NamesAsync(ServiceProvider services, Caller caller)
    {
        await using var scope = services.CreateAsyncScope();
        scope.ServiceProvider.GetRequiredService<CallerScope>().Set(caller);
        return string.Join(',', await Db(scope).Suppliers.Select(s => s.Name).ToListAsync());
    }

    private async Task<uint> VersionAsync(Caller caller)
    {
        await using var scope = _database.NewScope(caller);
        return await Db(scope).Suppliers.Select(s => s.Version).SingleAsync();
    }

    private async Task<int> PaymentDaysAsync(Caller caller)
    {
        await using var scope = _database.NewScope(caller);
        return await Db(scope).Suppliers.Select(s => s.PaymentDays).SingleAsync();
    }
}
