using System.Security.Claims;
using Microsoft.AspNetCore.Authorization;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Options;
using Samples.Auth.Cognito;

namespace Samples.Tests.Auth;

public sealed class CognitoRegistrationTests
{
    private const string Issuer = "https://cognito-idp.eu-west-1.amazonaws.com/eu-west-1_ABC123";

    private TokenIssuer _issuer = null!;
    private ServiceProvider _provider = null!;

    [SetUp]
    public void SetUp()
    {
        _issuer = new TokenIssuer(Issuer);
        var services = new ServiceCollection()
            .AddLogging()
            .AddSingleton<IConfiguration>(Settings("web-client"))
            .AddCognitoApi();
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
    public Task Should_StopTheService_When_NoClientIsAllowed() => AssertStartFailsAsync(Settings());

    [TestCase("")]
    [TestCase(" ")]
    public Task Should_StopTheService_When_AnAllowedClientIsBlank(string clientId) =>
        AssertStartFailsAsync(Settings("web-client", clientId));

    [Test]
    public async Task Should_AcceptTheToken_When_ItsClientIsAllowed()
    {
        var result = await TokenIssuer.AuthenticateAsync(_provider, _issuer.Issue(AccessToken("web-client")));

        Assert.That(result.Failure, Is.Null);
        Assert.That(result.Principal!.FindFirstValue("sub"), Is.EqualTo("user-1"));
    }

    [Test]
    public async Task Should_RefuseTheToken_When_ItsClientIsUnknown()
    {
        var result = await TokenIssuer.AuthenticateAsync(_provider, _issuer.Issue(AccessToken("other-client")));

        Assert.That(result.Failure?.Message, Is.EqualTo("The token belongs to a client that is not allowed."));
    }

    [Test]
    public async Task Should_RefuseTheToken_When_ItNamesNoClient()
    {
        var claims = AccessToken("web-client");
        claims.Remove("client_id");

        var result = await TokenIssuer.AuthenticateAsync(_provider, _issuer.Issue(claims));

        Assert.That(result.Failure?.Message, Is.EqualTo("The token belongs to a client that is not allowed."));
    }

    [Test]
    public async Task Should_RefuseTheToken_When_ItIsAnIdToken()
    {
        var idToken = _issuer.Issue(new Dictionary<string, object>
        {
            ["sub"] = "user-1", ["token_use"] = "id", ["aud"] = "web-client", ["client_id"] = "web-client",
        });

        var result = await TokenIssuer.AuthenticateAsync(_provider, idToken);

        Assert.That(result.Failure?.Message, Is.EqualTo("The token is not an access token."));
    }

    [TestCase("stock:read", true)]
    [TestCase("stock:write", false)]
    [TestCase("admins", true)]
    public async Task Should_FollowScopesAndGroups_When_APolicyIsEvaluated(string policy, bool allowed)
    {
        var result = await TokenIssuer.AuthenticateAsync(_provider, _issuer.Issue(AccessToken("web-client")));

        var decision = await _provider.GetRequiredService<IAuthorizationService>()
            .AuthorizeAsync(result.Principal!, null, policy);

        Assert.That(decision.Succeeded, Is.EqualTo(allowed));
    }

    [Test]
    public async Task Should_ReadTheUser_When_TheTokenIsAccepted()
    {
        var result = await TokenIssuer.AuthenticateAsync(_provider, _issuer.Issue(AccessToken("web-client")));

        var user = CurrentUser.From(result.Principal!);

        Assert.That(user.Subject, Is.EqualTo("user-1"));
        Assert.That(user.Groups, Is.EqualTo(new[] { "Admins", "Support" }));
        Assert.That(user.Scopes, Is.EqualTo(new[] { "openid", "https://api.yourco.com/stock.read" }));
    }

    [Test]
    public async Task Should_RefuseAnAnonymousCaller_When_AnEndpointStatesNoPolicy()
    {
        var fallback = await _provider.GetRequiredService<IAuthorizationPolicyProvider>().GetFallbackPolicyAsync();

        var decision = await _provider.GetRequiredService<IAuthorizationService>()
            .AuthorizeAsync(new ClaimsPrincipal(new ClaimsIdentity()), null, fallback!);

        Assert.That(decision.Succeeded, Is.False);
    }

    private static Dictionary<string, object> AccessToken(string clientId) => new()
    {
        ["sub"] = "user-1",
        ["username"] = "ada",
        ["token_use"] = "access",
        ["client_id"] = clientId,
        ["scope"] = "openid https://api.yourco.com/stock.read",
        ["cognito:groups"] = new[] { "Admins", "Support" },
    };

    private static ConfigurationManager Settings(params string[] clientIds)
    {
        var settings = new ConfigurationManager
        {
            ["Cognito:Region"] = "eu-west-1",
            ["Cognito:UserPoolId"] = "eu-west-1_ABC123",
        };
        settings.AddInMemoryCollection(clientIds.Select(
            (id, index) => KeyValuePair.Create<string, string?>($"Cognito:AllowedClientIds:{index}", id)));
        return settings;
    }

    private static async Task AssertStartFailsAsync(ConfigurationManager settings)
    {
        var builder = Host.CreateEmptyApplicationBuilder(new HostApplicationBuilderSettings());
        builder.Configuration.AddInMemoryCollection(settings.AsEnumerable());
        builder.Services.AddCognitoApi();
        using var host = builder.Build();

        var failure = await Assert.ThrowsAsync<OptionsValidationException>(() => host.StartAsync());

        Assert.That(failure!.Message, Does.StartWith("Cognito:AllowedClientIds must name at least one app client"));
    }
}
