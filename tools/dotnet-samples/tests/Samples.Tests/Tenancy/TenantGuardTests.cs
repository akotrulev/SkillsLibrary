using Microsoft.EntityFrameworkCore;
using Samples.Tenancy;

namespace Samples.Tests.Tenancy;

public sealed class TenantGuardTests
{
    [TestCase(EntityState.Added)]
    [TestCase(EntityState.Modified)]
    [TestCase(EntityState.Deleted)]
    public async Task Should_RefuseToSave_When_TheRowBelongsToAnotherTenant(EntityState state)
    {
        await using var db = NewOfflineContext(SuppliersDatabase.NewCaller());
        db.Entry(Supplier.Register(Guid.CreateVersion7(), SuppliersDatabase.NewSupplier("Planted"), SuppliersDatabase.Noon)).State = state;

        var refused = await Assert.ThrowsAsync<InvalidOperationException>(() => db.SaveChangesAsync());

        Assert.That(refused!.Message, Is.EqualTo("A row of another tenant was about to be written."));
    }

    [Test]
    public void Should_RefuseToSave_When_TheSaveIsSynchronous()
    {
        using var db = NewOfflineContext(SuppliersDatabase.NewCaller());
        db.Suppliers.Add(Supplier.Register(Guid.CreateVersion7(), SuppliersDatabase.NewSupplier("Planted"), SuppliersDatabase.Noon));

        Assert.Throws<InvalidOperationException>(() => db.SaveChanges());
    }

    private static SuppliersDbContext NewOfflineContext(Caller caller)
    {
        var scope = new CallerScope();
        scope.Set(caller);
        return new SuppliersDbContext(
            new DbContextOptionsBuilder<SuppliersDbContext>()
                .UseNpgsql("Host=unused").AddInterceptors(new TenantGuard(scope)).Options,
            scope);
    }
}
