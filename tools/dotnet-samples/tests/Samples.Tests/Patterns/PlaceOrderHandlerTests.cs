using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Time.Testing;
using Samples.Patterns;
using Samples.Persistence;

namespace Samples.Tests.Patterns;

public sealed class PlaceOrderHandlerTests
{
    private static readonly DateTimeOffset Noon = new(2026, 12, 1, 12, 0, 0, TimeSpan.Zero);
    private static readonly PlaceOrder Command = new(
        Guid.CreateVersion7(), "SEK", 11.5m, [new NewOrderLine(Guid.CreateVersion7(), 2, 1050)]);

    [Test]
    public async Task Should_SaveTheOrder_When_ItIsPlaced()
    {
        var saved = new SavedOrders();
        await using var db = NewContext(saved);

        var id = await new PlaceOrderHandler(db, new FakeTimeProvider(Noon)).HandleAsync(Command, CancellationToken.None);

        var order = saved.Orders.Single();
        Assert.That(
            (order.Id, order.CustomerId, order.Currency, order.ExchangeRate, order.TotalMinor, order.PlacedAt),
            Is.EqualTo((id, Command.CustomerId, "SEK", 11.5m, 2100L, Noon)));
    }

    [Test]
    public async Task Should_SaveNothing_When_TheCallerCancelled()
    {
        var saved = new SavedOrders();
        await using var db = NewContext(saved);
        var handler = new PlaceOrderHandler(db, new FakeTimeProvider(Noon));

        await Assert.ThrowsAsync<OperationCanceledException>(
            () => handler.HandleAsync(Command, new CancellationToken(canceled: true)));

        Assert.That(saved.Orders, Is.Empty);
    }

    private static OrdersDbContext NewContext(SavedOrders saved) =>
        new(new DbContextOptionsBuilder<OrdersDbContext>().UseNpgsql("Host=unused").AddInterceptors(saved).Options);
}
