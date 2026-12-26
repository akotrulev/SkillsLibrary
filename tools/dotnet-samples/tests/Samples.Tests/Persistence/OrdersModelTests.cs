using Microsoft.EntityFrameworkCore;
using Samples.Persistence;

namespace Samples.Tests.Persistence;

public sealed class OrdersModelTests
{
    [Test]
    public void Should_state_a_precision_When_a_property_is_decimal()
    {
        using var db = NewOfflineContext();

        var decimals = db.Model.GetEntityTypes()
            .SelectMany(entity => entity.GetFlattenedProperties())
            .Where(p => (Nullable.GetUnderlyingType(p.ClrType) ?? p.ClrType) == typeof(decimal))
            .ToList();

        Assert.That(decimals, Is.Not.Empty);
        Assert.That(decimals.Where(p => p.GetPrecision() is null), Is.Empty);
    }

    [Test]
    public void Should_map_the_version_to_xmin_When_the_engine_is_PostgreSQL()
    {
        using var db = NewOfflineContext();

        var version = db.Model.FindEntityType(typeof(Order))!.FindProperty(nameof(Order.Version))!;

        Assert.That((version.GetColumnName(), version.IsConcurrencyToken), Is.EqualTo(("xmin", true)));
    }

    [Test]
    public void Should_total_the_lines_When_an_order_is_placed()
    {
        var order = Order.Place(
            Guid.CreateVersion7(),
            "EUR",
            1m,
            [new NewOrderLine(Guid.CreateVersion7(), 2, 1050), new NewOrderLine(Guid.CreateVersion7(), 1, 300)],
            OrderBuilder.Noon);

        Assert.That(order.TotalMinor, Is.EqualTo(2400));
    }

    private static OrdersDbContext NewOfflineContext() =>
        new(new DbContextOptionsBuilder<OrdersDbContext>().UseNpgsql("Host=unused").Options);
}
