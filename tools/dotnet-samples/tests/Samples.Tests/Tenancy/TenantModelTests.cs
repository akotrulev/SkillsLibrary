using Microsoft.EntityFrameworkCore;
using Samples.Tenancy;

namespace Samples.Tests.Tenancy;

public sealed class TenantModelTests
{
    private SuppliersDbContext _db;

    [SetUp]
    public void OpenOfflineContext() =>
        _db = new SuppliersDbContext(
            new DbContextOptionsBuilder<SuppliersDbContext>().UseNpgsql("Host=unused").Options, new CallerScope());

    [TearDown]
    public void CloseContext() => _db.Dispose();

    [Test]
    public void Should_HaveTheTenantFilter_When_AnEntityIsInTheModel()
    {
        var entities = _db.Model.GetEntityTypes().ToList();

        Assert.That(entities, Is.Not.Empty);
        Assert.That(entities.Where(entity => entity.FindDeclaredQueryFilter(SupplierFilters.Tenant) is null), Is.Empty);
    }

    [Test]
    public void Should_StartWithTheTenant_When_AnIndexIsInTheModel()
    {
        var indexes = _db.Model.GetEntityTypes().SelectMany(entity => entity.GetIndexes()).ToList();

        Assert.That(indexes, Is.Not.Empty);
        Assert.That(indexes.Where(index => index.Properties[0].Name != nameof(ITenantOwned.TenantId)), Is.Empty);
    }
}
