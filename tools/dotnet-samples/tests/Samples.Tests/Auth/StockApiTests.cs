using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Routing;
using Microsoft.Extensions.DependencyInjection;
using Samples.Auth.Auth0;

namespace Samples.Tests.Auth;

public sealed class StockApiTests
{
    [Test]
    public async Task Should_LeaveOnlyHealthPublic_When_TheEndpointsAreMapped()
    {
        await using var app = StockApi.Build(
        [
            "--Auth0:Domain=yourco-dev.eu.auth0.com", "--Auth0:Audience=https://api.yourco.com",
            "--Inventory:BaseUrl=https://inventory.test/", "--Inventory:Audience=https://inventory",
            "--Inventory:ClientId=orders", "--Inventory:ClientSecret=secret",
        ]);

        var publicRoutes = ((IEndpointRouteBuilder)app).DataSources
            .SelectMany(source => source.Endpoints)
            .OfType<RouteEndpoint>()
            .Where(endpoint => endpoint.Metadata.GetMetadata<IAllowAnonymous>() is not null)
            .Select(endpoint => endpoint.RoutePattern.RawText);

        Assert.That(publicRoutes, Is.EqualTo(new[] { "/health/live" }));
    }
}
