using Microsoft.Extensions.Time.Testing;
using Samples.Patterns;
using Samples.Persistence;
using Samples.Tests.Persistence;

namespace Samples.Tests.Patterns;

[Category("Database")]
public sealed class OrderHandlersDatabaseTests
{
    private readonly OrdersDatabase _database = new();

    [OneTimeSetUp]
    public Task StartDatabase() => _database.StartAsync();

    [OneTimeTearDown]
    public async Task StopDatabase() => await _database.DisposeAsync();

    [Test]
    public async Task Should_StoreTheOrder_When_ItIsPlaced()
    {
        var command = new PlaceOrder(
            Guid.CreateVersion7(), "SEK", 11.5m, [new NewOrderLine(Guid.CreateVersion7(), 2, 1050)]);
        await using var db = _database.NewContext();

        var id = await new PlaceOrderHandler(db, new FakeTimeProvider(OrderBuilder.Noon))
            .HandleAsync(command, CancellationToken.None);

        var stored = await _database.ReadAsync(id);
        Assert.That(
            (stored.CustomerId, stored.Currency, stored.TotalMinor, stored.PlacedAt),
            Is.EqualTo((command.CustomerId, "SEK", 2100L, OrderBuilder.Noon)));
    }

    [Test]
    public async Task Should_ReturnTheOrder_When_ItsCustomerAsks()
    {
        var placed = await _database.PlaceAsync(new OrderBuilder().Build());
        await using var db = _database.NewContext();

        var found = await new GetOrderHandler(db)
            .HandleAsync(new GetOrder(placed.CustomerId, placed.Id), CancellationToken.None);

        Assert.That(found?.Id, Is.EqualTo(placed.Id));
    }

    [Test]
    public async Task Should_ReturnNothing_When_AnotherCustomerAsks()
    {
        var placed = await _database.PlaceAsync(new OrderBuilder().Build());
        await using var db = _database.NewContext();

        var found = await new GetOrderHandler(db)
            .HandleAsync(new GetOrder(Guid.CreateVersion7(), placed.Id), CancellationToken.None);

        Assert.That(found, Is.Null);
    }

    [Test]
    public async Task Should_ListOnlyTheLastThirtyDays_When_RecentOrdersAreRead()
    {
        var customerId = Guid.CreateVersion7();
        var recent = await _database.PlaceAsync(new OrderBuilder().ForCustomer(customerId).Build());
        await _database.PlaceAsync(
            new OrderBuilder().ForCustomer(customerId).PlacedAt(OrderBuilder.Noon.AddDays(-31)).Build());
        await using var db = _database.NewContext();

        var orders = await new OrderRepository(db, new FakeTimeProvider(OrderBuilder.Noon))
            .RecentAsync(customerId, 10, CancellationToken.None);

        Assert.That(orders.Select(o => o.Id), Is.EqualTo(new[] { recent.Id }));
    }
}
