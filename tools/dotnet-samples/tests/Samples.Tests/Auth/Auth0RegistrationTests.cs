using System.Security.Claims;
using Microsoft.AspNetCore.Authentication.OpenIdConnect;
using Microsoft.AspNetCore.Authorization;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;
using Microsoft.IdentityModel.Tokens;
using Samples.Auth.Auth0;

namespace Samples.Tests.Auth;

public sealed class Auth0RegistrationTests
{
    private const string Audience = "https://api.yourco.com";

    private TokenIssuer _issuer = null!;
    private ServiceProvider _provider = null!;

    [SetUp]
    public void SetUp()
    {
        _issuer = new TokenIssuer("https://yourco-dev.eu.auth0.com/");
        var services = new ServiceCollection().AddLogging().AddSingleton<IConfiguration>(Settings()).AddAuth0Api();
        _issuer.Trust(services);
        _provider = services.BuildServiceProvider();
    }

    [TearDown]
    public void TearDown()
    {
        _provider.Dispose();
        _issuer.Dispose();
    }

    [Test]
    public async Task Should_ReadTheUser_When_TheTokenIsValid()
    {
        var result = await TokenIssuer.AuthenticateAsync(_provider, _issuer.Issue(AccessToken(Audience)));

        var user = CurrentUser.From(result.Principal!);

        Assert.That((user.Subject, user.TenantId), Is.EqualTo(("auth0|1", "tenant-1")));
        Assert.That(user.Permissions, Is.EqualTo(new[] { "stock:read", "orders:read" }));
    }

    [Test]
    public async Task Should_RefuseTheToken_When_ItIsForAnotherApi()
    {
        var result = await TokenIssuer.AuthenticateAsync(_provider, _issuer.Issue(AccessToken("https://other")));

        Assert.That(result.Failure, Is.InstanceOf<SecurityTokenInvalidAudienceException>());
    }

    [Test]
    public async Task Should_RefuseTheToken_When_AnotherTenantIssuedIt()
    {
        var token = _issuer.Issue(AccessToken(Audience), iss: "https://other.eu.auth0.com/");

        var result = await TokenIssuer.AuthenticateAsync(_provider, token);

        Assert.That(result.Failure, Is.InstanceOf<SecurityTokenInvalidIssuerException>());
    }

    [Test]
    public async Task Should_RefuseTheToken_When_ItExpiredAMinuteAgo()
    {
        var token = _issuer.Issue(AccessToken(Audience), expiresIn: TimeSpan.FromMinutes(-1));

        var result = await TokenIssuer.AuthenticateAsync(_provider, token);

        Assert.That(result.Failure, Is.InstanceOf<SecurityTokenExpiredException>());
    }

    [Test]
    public async Task Should_RefuseTheToken_When_ItIsNotSignedWithRs256()
    {
        var result = await TokenIssuer.AuthenticateAsync(
            _provider, _issuer.Issue(AccessToken(Audience), _issuer.Ps256));

        Assert.That(result.Failure, Is.InstanceOf<SecurityTokenInvalidSignatureException>());
    }

    [TestCase("stock:read", true)]
    [TestCase("stock:write", false)]
    public async Task Should_FollowThePermissions_When_APolicyIsEvaluated(string policy, bool allowed)
    {
        var result = await TokenIssuer.AuthenticateAsync(_provider, _issuer.Issue(AccessToken(Audience)));

        var decision = await _provider.GetRequiredService<IAuthorizationService>()
            .AuthorizeAsync(result.Principal!, null, policy);

        Assert.That(decision.Succeeded, Is.EqualTo(allowed));
    }

    [Test]
    public async Task Should_RefuseAnAnonymousCaller_When_AnEndpointStatesNoPolicy()
    {
        var fallback = await _provider.GetRequiredService<IAuthorizationPolicyProvider>().GetFallbackPolicyAsync();

        var decision = await _provider.GetRequiredService<IAuthorizationService>()
            .AuthorizeAsync(new ClaimsPrincipal(new ClaimsIdentity()), null, fallback!);

        Assert.That(decision.Succeeded, Is.False);
    }

    [TestCase("Auth0:Domain")]
    [TestCase("Auth0:Audience")]
    public void Should_RefuseTheOptions_When_AValueIsMissing(string key)
    {
        var settings = Settings();
        settings[key] = null;
        using var provider = new ServiceCollection().AddSingleton<IConfiguration>(settings).AddAuth0Api().BuildServiceProvider();

        Assert.Throws<OptionsValidationException>(() => provider.GetRequiredService<IStartupValidator>().Validate());
    }

    [Test]
    public void Should_UseTheCodeFlowWithPkce_When_TheWebAppSignsIn()
    {
        using var provider = new ServiceCollection()
            .AddLogging()
            .AddSingleton<IConfiguration>(new ConfigurationManager
            {
                ["Auth0Web:Domain"] = "yourco-dev.eu.auth0.com",
                ["Auth0Web:ClientId"] = "web",
                ["Auth0Web:ClientSecret"] = "secret",
            })
            .AddAuth0Web()
            .BuildServiceProvider();

        var oidc = provider.GetRequiredService<IOptionsMonitor<OpenIdConnectOptions>>()
            .Get(OpenIdConnectDefaults.AuthenticationScheme);

        Assert.That(
            (oidc.Authority, oidc.ResponseType, oidc.UsePkce, oidc.CallbackPath.Value, oidc.SignedOutCallbackPath.Value),
            Is.EqualTo(("https://yourco-dev.eu.auth0.com/", "code", true, "/signin-oidc", "/signout-callback-oidc")));
        Assert.That(oidc.Scope, Is.EquivalentTo(new[] { "openid", "profile" }));
    }

    private static Dictionary<string, object> AccessToken(string audience) => new()
    {
        ["sub"] = "auth0|1",
        ["aud"] = audience,
        ["https://yourco.com/tenant_id"] = "tenant-1",
        ["permissions"] = new[] { "stock:read", "orders:read" },
    };

    private static ConfigurationManager Settings() => new()
    {
        ["Auth0:Domain"] = "yourco-dev.eu.auth0.com",
        ["Auth0:Audience"] = Audience,
    };
}
