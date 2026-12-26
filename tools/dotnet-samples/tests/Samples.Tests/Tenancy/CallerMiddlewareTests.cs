using System.Security.Claims;
using Microsoft.AspNetCore.Http;
using Samples.Tenancy;

namespace Samples.Tests.Tenancy;

public sealed class CallerMiddlewareTests
{
    private static readonly Guid TenantId = Guid.Parse("00000000-0000-7000-8000-000000000001");

    private readonly CallerMiddleware _middleware = new(_ => Task.CompletedTask);

    [Test]
    public async Task Should_WorkForTheTenantOfTheToken_When_TheRequestNamesAnother()
    {
        var scope = new CallerScope();
        var http = NewRequest(new Claim(TenantIdentity.Claim, TenantId.ToString()), new Claim("sub", "auth0|anna"));
        http.Request.QueryString = new QueryString("?tenant_id=00000000-0000-7000-8000-000000000002");

        await _middleware.InvokeAsync(http, scope);

        Assert.That(scope.Caller, Is.EqualTo(new Caller(TenantId, "auth0|anna")));
    }

    [Test]
    public async Task Should_SetNobody_When_TheTokenHasNoTenant()
    {
        var scope = new CallerScope();

        await _middleware.InvokeAsync(NewRequest(new Claim("sub", "auth0|anna")), scope);

        Assert.That(scope.IsSet, Is.False);
    }

    [Test]
    public void Should_Refuse_When_AScopeIsGivenASecondCaller()
    {
        var scope = new CallerScope();
        scope.Set(new Caller(TenantId, "auth0|anna"));

        Assert.Throws<InvalidOperationException>(() => scope.Set(new Caller(TenantId, "auth0|boris")));
    }

    private static DefaultHttpContext NewRequest(params Claim[] claims) =>
        new() { User = new ClaimsPrincipal(new ClaimsIdentity(claims, "Bearer")) };
}
