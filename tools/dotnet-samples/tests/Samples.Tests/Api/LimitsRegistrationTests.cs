using System.Net;
using System.Security.Claims;
using System.Threading.RateLimiting;
using Microsoft.AspNetCore.Cors.Infrastructure;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.RateLimiting;
using Microsoft.AspNetCore.Server.Kestrel.Core;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;
using Samples.Api;

namespace Samples.Tests.Api;

public sealed class LimitsRegistrationTests
{
    private ServiceProvider _provider = null!;

    [SetUp]
    public void SetUp() => _provider = new ServiceCollection()
        .AddLogging()
        .AddSingleton<IConfiguration>(new ConfigurationManager
        {
            ["Limits:RequestsPerMinute"] = "2",
            ["Limits:MaxBodyBytes"] = "2048",
            ["Limits:AllowedOrigins:0"] = "https://app.example.com",
        })
        .AddLimits()
        .BuildServiceProvider();

    [TearDown]
    public void TearDown() => _provider.Dispose();

    [Test]
    public void Should_RefuseTheThirdRequest_When_OneUserSentTwo()
    {
        var limiter = Options<RateLimiterOptions>().GlobalLimiter!;

        var leases = Enumerable.Range(0, 3).Select(_ => limiter.AttemptAcquire(Request("ada", "10.0.0.1")).IsAcquired);

        Assert.That(leases, Is.EqualTo(new[] { true, true, false }));
    }

    [Test]
    public void Should_ServeAnotherUser_When_OneBehindTheSameAddressIsRefused()
    {
        var limiter = Options<RateLimiterOptions>().GlobalLimiter!;
        limiter.AttemptAcquire(Request("ada", "10.0.0.1"), permitCount: 2);

        using var lease = limiter.AttemptAcquire(Request("grace", "10.0.0.1"));

        Assert.That(lease.IsAcquired, Is.True);
    }

    [TestCase("10.0.0.1", false)]
    [TestCase("10.0.0.2", true)]
    public void Should_CountByAddress_When_TheCallerIsAnonymous(string address, bool served)
    {
        var limiter = Options<RateLimiterOptions>().GlobalLimiter!;
        limiter.AttemptAcquire(Request(null, "10.0.0.1"), permitCount: 2);

        using var lease = limiter.AttemptAcquire(Request(null, address));

        Assert.That(lease.IsAcquired, Is.EqualTo(served));
    }

    [Test]
    public async Task Should_SayWhenToRetry_When_ARequestIsRefused()
    {
        var options = Options<RateLimiterOptions>();
        var http = Request("ada", "10.0.0.1");
        options.GlobalLimiter!.AttemptAcquire(http, permitCount: 2);
        using RateLimitLease refused = options.GlobalLimiter!.AttemptAcquire(http);

        await options.OnRejected!(new OnRejectedContext { HttpContext = http, Lease = refused }, CancellationToken.None);

        Assert.That(options.RejectionStatusCode, Is.EqualTo(429));
        Assert.That(int.Parse(http.Response.Headers.RetryAfter.ToString()), Is.InRange(1, 60));
    }

    [Test]
    public void Should_LimitTheBody_When_KestrelIsConfigured() =>
        Assert.That(Options<KestrelServerOptions>().Limits.MaxRequestBodySize, Is.EqualTo(2048));

    [TestCase("https://app.example.com", true)]
    [TestCase("https://evil.example.com", false)]
    public void Should_AllowOnlyTheListedOrigin_When_ABrowserAsks(string origin, bool allowed)
    {
        var cors = Options<CorsOptions>();

        Assert.That(cors.GetPolicy(cors.DefaultPolicyName)!.IsOriginAllowed(origin), Is.EqualTo(allowed));
    }

    private T Options<T>() where T : class => _provider.GetRequiredService<IOptions<T>>().Value;

    private static DefaultHttpContext Request(string? user, string address)
    {
        var identity = user is null ? new ClaimsIdentity() : new ClaimsIdentity([new Claim("sub", user)], "Bearer", "sub", "role");
        return new DefaultHttpContext
        {
            User = new ClaimsPrincipal(identity),
            Connection = { RemoteIpAddress = IPAddress.Parse(address) },
        };
    }
}
