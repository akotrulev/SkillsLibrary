using System.Diagnostics.CodeAnalysis;
using Microsoft.EntityFrameworkCore;
using Samples.MoneyAndTime;
using Testcontainers.PostgreSql;

namespace Samples.Tests.MoneyAndTime;

[Category("Database")]
public sealed class SalesDatabaseTests
{
    private static readonly Currency Eur = Currency.Of("EUR");
    private static readonly Currency Jpy = Currency.Of("JPY");

    private readonly PostgreSqlContainer _container = new PostgreSqlBuilder("postgres:18-alpine").Build();
    private SalesDbContext _db;

    [OneTimeSetUp]
    [SuppressMessage("ApiDesign", "RS0030", Justification = "The schema of a container this test run created.")]
    public async Task StartDatabase()
    {
        await _container.StartAsync();
        await using var db = NewContext();
        await db.Database.EnsureCreatedAsync();
    }

    [OneTimeTearDown]
    public async Task StopDatabase() => await _container.DisposeAsync();

    [SetUp]
    public void OpenContext() => _db = NewContext();

    [TearDown]
    public async Task CloseContext() => await _db.DisposeAsync();

    [Test]
    public async Task Should_ReadBackTheSameAmount_When_ASaleIsStored()
    {
        var sale = await SellAsync(Money.OfMinor(1999, Eur), new DateTimeOffset(2026, 1, 15, 12, 0, 0, TimeSpan.Zero));

        var stored = await _db.Sales.AsNoTracking().SingleAsync(s => s.Id == sale.Id);

        Assert.That((stored.Price, stored.DueOn), Is.EqualTo((Money.OfMinor(1999, Eur), new DateOnly(2026, 3, 29))));
    }

    [Test]
    public async Task Should_TotalEachCurrency_When_TheDayHas25Hours()
    {
        await SellAsync(Money.OfMinor(1, Eur), new DateTimeOffset(2026, 10, 24, 20, 59, 59, TimeSpan.Zero));
        await SellAsync(Money.OfMinor(1000, Eur), new DateTimeOffset(2026, 10, 24, 21, 0, 0, TimeSpan.Zero));
        await SellAsync(Money.OfMinor(250, Eur), new DateTimeOffset(2026, 10, 25, 21, 59, 59, TimeSpan.Zero));
        await SellAsync(Money.OfMinor(1500, Jpy), new DateTimeOffset(2026, 10, 25, 12, 0, 0, TimeSpan.Zero));
        await SellAsync(Money.OfMinor(1, Eur), new DateTimeOffset(2026, 10, 25, 22, 0, 0, TimeSpan.Zero));
        var calendar = new BusinessCalendar(TimeProvider.System, TimeZoneInfo.FindSystemTimeZoneById("Europe/Sofia"));

        var totals = await new SalesReport(_db, calendar).TotalsOfAsync(new DateOnly(2026, 10, 25), CancellationToken.None);

        Assert.That(totals, Is.EquivalentTo(new[] { Money.OfMinor(1250, Eur), Money.OfMinor(1500, Jpy) }));
    }

    private async Task<Sale> SellAsync(Money price, DateTimeOffset at)
    {
        var sale = Sale.Of(price, new DateOnly(2026, 3, 29), at);
        await using var db = NewContext();
        db.Sales.Add(sale);
        await db.SaveChangesAsync();
        return sale;
    }

    private SalesDbContext NewContext() =>
        new(new DbContextOptionsBuilder<SalesDbContext>().UseNpgsql(_container.GetConnectionString()).Options);
}
