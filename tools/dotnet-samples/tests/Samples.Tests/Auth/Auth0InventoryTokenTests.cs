using System.Net;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Time.Testing;
using Samples.Auth;
using Samples.Auth.Auth0;

namespace Samples.Tests.Auth;

public sealed class Auth0InventoryTokenTests
{
    private FakeTimeProvider _clock = null!;
    private IdentityProviderStub _identity = null!;
    private ServiceProvider _provider = null!;

    [SetUp]
    public void SetUp()
    {
        _clock = new FakeTimeProvider(new DateTimeOffset(2026, 12, 1, 12, 0, 0, TimeSpan.Zero));
        _identity = new IdentityProviderStub();
        _provider = new ServiceCollection()
            .AddLogging()
            .AddSingleton<TimeProvider>(_clock)
            .AddSingleton<IConfiguration>(Settings())
            .AddAuth0Api()
            .AddInventory()
            .ConfigureHttpClientDefaults(http => http.ConfigurePrimaryHttpMessageHandler(() => _identity))
            .BuildServiceProvider(validateScopes: true);
    }

    [TearDown]
    public void TearDown()
    {
        _provider.Dispose();
        _identity.Dispose();
    }

    [Test]
    public async Task Should_SendTheToken_When_TheDownstreamIsCalled()
    {
        _identity.Answer();
        await using var scope = _provider.CreateAsyncScope();

        var inStock = await scope.ServiceProvider.GetRequiredService<IInventoryClient>()
            .CountInStockAsync("SKU-1", CancellationToken.None);

        Assert.That(inStock, Is.EqualTo(7));
        Assert.That(_identity.StockCredentials, Is.EqualTo(new[] { "Bearer token-1" }));
    }

    [Test]
    public async Task Should_AskForOneToken_When_ManyCallersArriveTogether()
    {
        var tokens = await RequestTogetherAsync(50);

        Assert.That(tokens, Is.All.EqualTo("token-1"));
        Assert.That(_identity.TokenRequests, Is.EqualTo(1));
    }

    [Test]
    public async Task Should_KeepTheToken_When_MoreThanAMinuteIsLeft()
    {
        await RequestTogetherAsync(1);
        _clock.Advance(TimeSpan.FromSeconds(3539));

        var tokens = await RequestTogetherAsync(50);

        Assert.That(tokens, Is.All.EqualTo("token-1"));
    }

    [Test]
    public async Task Should_RefreshOnce_When_ManyCallersArriveAMinuteBeforeExpiry()
    {
        await RequestTogetherAsync(1);
        _clock.Advance(TimeSpan.FromSeconds(3540));

        var tokens = await RequestTogetherAsync(50);

        Assert.That(tokens, Is.All.EqualTo("token-2"));
        Assert.That(_identity.TokenRequests, Is.EqualTo(2));
    }

    [Test]
    public async Task Should_AskAgain_When_TheFirstRequestFailed()
    {
        _identity.TokenStatus = HttpStatusCode.ServiceUnavailable;
        await Assert.ThrowsAsync<HttpRequestException>(() => RequestTogetherAsync(1));
        _identity.TokenStatus = HttpStatusCode.OK;

        var tokens = await RequestTogetherAsync(1);

        Assert.That(tokens, Is.EqualTo(new[] { "token-2" }));
    }

    [Test]
    public async Task Should_UseTheClientCredentialsGrant_When_ATokenIsRequested()
    {
        await RequestTogetherAsync(1);

        Assert.That(_identity.TokenBodies, Is.EqualTo(new[]
        {
            "https://yourco-dev.eu.auth0.com/oauth/token grant_type=client_credentials&client_id=orders&client_secret=secret&audience=https%3A%2F%2Finventory",
        }));
    }

    private async Task<string[]> RequestTogetherAsync(int callers)
    {
        var tokens = _provider.GetRequiredService<InventoryTokenProvider>();
        var requests = Enumerable.Range(0, callers).Select(_ => tokens.GetTokenAsync(CancellationToken.None)).ToArray();
        _identity.Answer();
        return await Task.WhenAll(requests);
    }

    private static ConfigurationManager Settings() => new()
    {
        ["Inventory:BaseUrl"] = "https://inventory.test/",
        ["Inventory:ClientId"] = "orders",
        ["Inventory:ClientSecret"] = "secret",
        ["Auth0:Domain"] = "yourco-dev.eu.auth0.com",
        ["Auth0:Audience"] = "https://api.yourco.com",
        ["Inventory:Audience"] = "https://inventory",
    };
}
