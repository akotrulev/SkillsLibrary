using System.Text.Json;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http.Json;
using Microsoft.AspNetCore.Http.Timeouts;
using Microsoft.AspNetCore.RateLimiting;
using Microsoft.AspNetCore.Routing;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Diagnostics.HealthChecks;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Options;
using Samples.Api;
using Samples.Persistence;

namespace Samples.Tests.Api;

public sealed class OrdersApiTests
{
    private static readonly string[] Settings =
    [
        "--urls=http://127.0.0.1:0",
        "--ConnectionStrings:Orders=Host=unused",
        "--Auth0:Domain=yourco-dev.eu.auth0.com",
        "--Auth0:Audience=https://api.yourco.com",
        "--Quotes:BaseUrl=https://quotes.test/",
        "--OTEL_EXPORTER_OTLP_ENDPOINT=http://127.0.0.1:1",
        "--Serilog:MinimumLevel:Default=Fatal",
    ];

    [Test]
    public async Task Should_Start_When_TheSettingsAreComplete()
    {
        await using var app = OrdersApi.Build(Settings);

        await app.StartAsync();

        var lifetime = app.Services.GetRequiredService<IHostApplicationLifetime>();
        Assert.That(lifetime.ApplicationStarted.IsCancellationRequested, Is.True);
    }

    [Test]
    public void Should_NotBuild_When_ADependencyIsNotRegistered()
    {
        var builder = OrdersApi.CreateBuilder(Settings);
        builder.Services.AddScoped<NeedsUnregistered>();

        var error = Assert.Throws<AggregateException>(() => builder.Build());

        Assert.That(error.Message, Does.Contain(nameof(Unregistered)));
    }

    [Test]
    public void Should_NotBuild_When_ASingletonHoldsAScopedService()
    {
        var builder = OrdersApi.CreateBuilder(Settings);
        builder.Services.AddSingleton<HoldsDbContext>();

        var error = Assert.Throws<AggregateException>(() => builder.Build());

        Assert.That(error.Message, Does.Contain("Cannot consume scoped service"));
    }

    [Test]
    public void Should_NameTheKey_When_TheConnectionStringIsMissing()
    {
        var error = Assert.Throws<InvalidOperationException>(() => OrdersApi.CreateBuilder([]));

        Assert.That(error.Message, Is.EqualTo("ConnectionStrings:Orders is not set."));
    }

    [TestCase("--Quotes:BaseUrl=http://quotes.test/")]
    [TestCase("--Quotes:BaseUrl=quotes")]
    [TestCase("--Limits:RequestsPerMinute=0")]
    [TestCase("--Limits:RequestSeconds=0")]
    [TestCase("--Limits:MaxBodyBytes=0")]
    [TestCase("--Limits:AllowedOrigins:0=*")]
    [TestCase("--Limits:AllowedOrigins:0=http://app.example.com")]
    [TestCase("--Limits:AllowedOrigins:0=https://app.example.com/")]
    public async Task Should_NotStart_When_ASettingIsInvalid(string setting) =>
        await Assert.ThrowsAsync<OptionsValidationException>(async () =>
        {
            await using var app = OrdersApi.Build([.. Settings, setting]);
            await app.StartAsync();
        });

    [TestCase("Production", new[] { "/health/live", "/health/ready" })]
    [TestCase("Development", new[] { "/health/live", "/health/ready", "/openapi/{documentName}.json" })]
    public async Task Should_LeaveOnlyTheseRoutesPublic_When_TheEndpointsAreMapped(string environment, string[] expected)
    {
        await using var app = OrdersApi.Build([.. Settings, $"--environment={environment}"]);

        var publicRoutes = Endpoints(app)
            .Where(endpoint => endpoint.Metadata.GetMetadata<IAllowAnonymous>() is not null)
            .Select(endpoint => endpoint.RoutePattern.RawText);

        Assert.That(publicRoutes, Is.EquivalentTo(expected));
    }

    [Test]
    public async Task Should_AskForAPermission_When_AnOrderRouteIsMapped()
    {
        await using var app = OrdersApi.Build(Settings);

        var policies = Endpoints(app)
            .Where(endpoint => endpoint.RoutePattern.RawText!.StartsWith("/orders", StringComparison.Ordinal))
            .Select(endpoint => (endpoint.RoutePattern.RawText, endpoint.Metadata.GetMetadata<IAuthorizeData>()?.Policy));

        Assert.That(policies, Is.EquivalentTo(new[]
        {
            ("/orders/", "orders:read"), ("/orders/{id:guid}", "orders:read"), ("/orders/", "orders:write"),
        }));
    }

    [Test]
    public async Task Should_CheckTheDatabaseForReadinessOnly_When_HealthIsRegistered()
    {
        await using var app = OrdersApi.Build(Settings);

        var checks = app.Services.GetRequiredService<IOptions<HealthCheckServiceOptions>>().Value.Registrations;

        Assert.That(checks.Select(check => (check.Name, string.Join(',', check.Tags))),
            Is.EqualTo(new[] { ("orders-database", "ready") }));
    }

    [Test]
    public async Task Should_AnswerAProbeInTime_When_CallersAreLimited()
    {
        await using var app = OrdersApi.Build(Settings);

        var probes = Endpoints(app)
            .Where(endpoint => endpoint.RoutePattern.RawText!.StartsWith("/health", StringComparison.Ordinal))
            .Select(endpoint => (
                endpoint.Metadata.GetMetadata<RequestTimeoutPolicy>()?.Timeout,
                endpoint.Metadata.GetMetadata<DisableRateLimitingAttribute>() is not null));

        Assert.That(probes, Is.EqualTo(new[] { (TimeSpan.FromSeconds(2), true), (TimeSpan.FromSeconds(2), true) }));
    }

    [Test]
    public async Task Should_LetARequestFinish_When_TheHostStops()
    {
        await using var app = OrdersApi.Build(Settings);

        var request = app.Services.GetRequiredService<IOptions<RequestTimeoutOptions>>().Value.DefaultPolicy!.Timeout;
        var shutdown = app.Services.GetRequiredService<IOptions<HostOptions>>().Value.ShutdownTimeout;

        Assert.That((request, shutdown), Is.EqualTo((TimeSpan.FromSeconds(10), TimeSpan.FromSeconds(20))));
    }

    [Test]
    public async Task Should_WriteTheStatusByName_When_AnOrderIsSerialized()
    {
        await using var app = OrdersApi.Build(Settings);
        var json = app.Services.GetRequiredService<IOptions<JsonOptions>>().Value.SerializerOptions;

        Assert.That(JsonSerializer.Serialize(OrderStatus.Pending, json), Is.EqualTo("\"Pending\""));
    }

    private static IEnumerable<RouteEndpoint> Endpoints(WebApplication app) =>
        ((IEndpointRouteBuilder)app).DataSources.SelectMany(source => source.Endpoints).OfType<RouteEndpoint>();

    private sealed class Unregistered;

    private sealed class NeedsUnregistered(Unregistered missing)
    {
        public Unregistered Missing => missing;
    }

    private sealed class HoldsDbContext(OrdersDbContext db)
    {
        public OrdersDbContext Db => db;
    }
}
