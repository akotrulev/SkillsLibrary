using System.Collections.Concurrent;
using System.Net;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Http.Resilience;
using Microsoft.Extensions.Options;
using Samples.Api;
using Samples.Auth;
using Samples.Auth.Auth0;
using Samples.Concurrency;

namespace Samples.Tests.Concurrency;

public sealed class OutboundCallsTests
{
    [TestCase("GET", new[] { 503, 200 }, 200, 2)]
    [TestCase("GET", new[] { 503, 503, 200 }, 200, 3)]
    [TestCase("GET", new[] { 503, 503, 503, 200 }, 503, 3)]
    [TestCase("GET", new[] { 404, 200 }, 404, 1)]
    [TestCase("POST", new[] { 503, 200 }, 503, 1)]
    [TestCase("PUT", new[] { 503, 200 }, 503, 1)]
    [TestCase("DELETE", new[] { 503, 200 }, 503, 1)]
    public async Task Should_RepeatOnlyASafeCall_When_TheServerFails(string method, int[] answers, int status, int calls)
    {
        using var server = new ServerStub(answers);
        await using var services = Services(server);
        using var request = new HttpRequestMessage(new HttpMethod(method), "https://stock.test/");

        using var response = await services.GetRequiredService<IHttpClientFactory>().CreateClient("stock").SendAsync(request);

        Assert.That(((int)response.StatusCode, server.Calls), Is.EqualTo((status, calls)));
    }

    [TestCase(nameof(QuotesClient))]
    [TestCase(nameof(IInventoryClient))]
    public async Task Should_EndBeforeTheRequestDoes_When_AClientOfTheSamplesCalls(string client)
    {
        await using var services = new ServiceCollection()
            .AddLogging()
            .AddSingleton<IConfiguration>(new ConfigurationManager
            {
                ["Quotes:BaseUrl"] = "https://quotes.test/",
                ["Inventory:BaseUrl"] = "https://inventory.test/",
                ["Inventory:Audience"] = "https://inventory",
                ["Inventory:ClientId"] = "orders",
                ["Inventory:ClientSecret"] = "secret",
            })
            .AddOrders("Host=unused")
            .AddInventory()
            .BuildServiceProvider();

        using var http = services.GetRequiredService<IHttpClientFactory>().CreateClient(client);

        var retries = services.GetRequiredService<IOptionsMonitor<HttpStandardResilienceOptions>>().Get($"{client}-standard");
        Assert.That(
            (http.Timeout, retries.TotalRequestTimeout.Timeout), Is.EqualTo((TimeSpan.FromSeconds(5), TimeSpan.FromSeconds(4.5))));
    }

    private static ServiceProvider Services(ServerStub server)
    {
        var services = new ServiceCollection().AddLogging();
        services.AddHttpClient("stock").AddOutboundResilience().ConfigurePrimaryHttpMessageHandler(() => server);
        return services.BuildServiceProvider();
    }

    private sealed class ServerStub(int[] answers) : HttpMessageHandler
    {
        private readonly ConcurrentQueue<int> _answers = new(answers);
        private int _calls;

        public int Calls => _calls;

        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken ct)
        {
            Interlocked.Increment(ref _calls);
            _answers.TryDequeue(out var status);
            return Task.FromResult(new HttpResponseMessage((HttpStatusCode)status));
        }
    }
}
