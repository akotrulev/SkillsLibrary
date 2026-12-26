using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.OutputCaching;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.DependencyInjection;
using Samples.Caching;

namespace Samples.Tests.Caching;

public sealed class PublicPricesTests
{
    private WebApplication _app = null!;
    private HttpClient _client = null!;
    private int _loads;

    [SetUp]
    public async Task SetUp()
    {
        _loads = 0;
        var builder = WebApplication.CreateSlimBuilder();
        builder.WebHost.UseTestServer();
        builder.Services.AddPublicPrices();
        _app = builder.Build();
        _app.UseOutputCache();
        _app.MapPublicPrices((currency, _) =>
            Task.FromResult(new PriceList([new PriceItem("SKU-1", currency, Interlocked.Increment(ref _loads))])));
        await _app.StartAsync();
        _client = _app.GetTestClient();
    }

    [TearDown]
    public async Task TearDown()
    {
        _client.Dispose();
        await _app.DisposeAsync();
    }

    [TestCase("/public-prices?currency=EUR", 1)]
    [TestCase("/public-prices?currency=EUR&noise=1", 1)]
    [TestCase("/public-prices?currency=SEK", 2)]
    public async Task Should_LoadPerCurrency_When_ASecondRequestArrives(string second, int expected)
    {
        await _client.GetStringAsync("/public-prices?currency=EUR");
        await _client.GetStringAsync(second);

        Assert.That(_loads, Is.EqualTo(expected));
    }

    [Test]
    public async Task Should_LoadAgain_When_ThePricesAreForgotten()
    {
        await _client.GetStringAsync("/public-prices?currency=EUR");
        await _app.Services.GetRequiredService<IOutputCacheStore>().ForgetPublicPricesAsync();
        await _client.GetStringAsync("/public-prices?currency=EUR");

        Assert.That(_loads, Is.EqualTo(2));
    }
}
