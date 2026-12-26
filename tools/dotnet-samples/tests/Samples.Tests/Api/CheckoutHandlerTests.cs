using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Time.Testing;
using Samples.Api;
using Samples.Patterns;
using Samples.Persistence;
using Samples.Tests.Patterns;

namespace Samples.Tests.Api;

public sealed class CheckoutHandlerTests
{
    private static readonly Guid Customer = Guid.Parse("0198c0de-0000-7000-8000-00000000000c");
    private static readonly Guid Known = Guid.Parse("0198c0de-0000-7000-8000-000000000001");
    private static readonly Guid Unknown = Guid.Parse("0198c0de-0000-7000-8000-000000000002");

    private SavedOrders _saved = null!;

    [SetUp]
    public void SetUp() => _saved = new SavedOrders();

    [Test]
    public async Task Should_TakePriceAndRateFromTheServer_When_AnOrderIsPlaced()
    {
        var id = await HandleAsync(new PlaceOrderRequest("SEK", [new PlaceOrderLine(Known, 2)]));

        var order = _saved.Orders.Single();
        Assert.That(
            (order.Id, order.CustomerId, order.Currency, order.ExchangeRate, order.TotalMinor),
            Is.EqualTo((id, Customer, "SEK", 11.5m, 2100L)));
    }

    [Test]
    public async Task Should_StoreNothing_When_AProductHasNoPrice()
    {
        var id = await HandleAsync(new PlaceOrderRequest("SEK", [new PlaceOrderLine(Known, 2), new PlaceOrderLine(Unknown, 1)]));

        Assert.That(id, Is.Null);
        Assert.That(_saved.Orders, Is.Empty);
    }

    [Test]
    public async Task Should_AskOnceForAProduct_When_TwoLinesHoldIt()
    {
        var quotes = new QuotesStub($$$"""{"exchangeRate":11.5,"pricesMinor":{"{{{Known}}}":1050}}""");

        await HandleAsync(new PlaceOrderRequest("SEK", [new PlaceOrderLine(Known, 2), new PlaceOrderLine(Known, 1)]), quotes);

        Assert.That(quotes.Requests, Is.EqualTo(new[] { new Uri($"https://quotes.test/quotes/SEK?products={Known}") }));
    }

    private async Task<Guid?> HandleAsync(PlaceOrderRequest request, QuotesStub? stub = null)
    {
        await using var db = new OrdersDbContext(
            new DbContextOptionsBuilder<OrdersDbContext>().UseNpgsql("Host=unused").AddInterceptors(_saved).Options);
        using var http = new HttpClient(stub ?? new QuotesStub($$$"""{"exchangeRate":11.5,"pricesMinor":{"{{{Known}}}":1050}}"""));
        http.BaseAddress = new Uri("https://quotes.test/");
        var handler = new CheckoutHandler(new QuotesClient(http), new PlaceOrderHandler(db, new FakeTimeProvider()));
        return await handler.HandleAsync(Customer, request, CancellationToken.None);
    }
}
