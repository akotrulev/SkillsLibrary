using System.Security.Cryptography;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Authentication.JwtBearer;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.IdentityModel.JsonWebTokens;
using Microsoft.IdentityModel.Protocols;
using Microsoft.IdentityModel.Protocols.OpenIdConnect;
using Microsoft.IdentityModel.Tokens;

namespace Samples.Tests.Auth;

internal sealed class TokenIssuer(string issuer) : IDisposable
{
    private readonly RSA _rsa = RSA.Create(2048);

    public SigningCredentials Rs256 => new(Key, SecurityAlgorithms.RsaSha256);

    public SigningCredentials Ps256 => new(Key, SecurityAlgorithms.RsaSsaPssSha256);

    public string Issue(
        Dictionary<string, object> claims, SigningCredentials? credentials = null, TimeSpan? expiresIn = null, string? iss = null)
    {
        var now = TimeProvider.System.GetUtcNow().UtcDateTime;
        return new JsonWebTokenHandler().CreateToken(new SecurityTokenDescriptor
        {
            Issuer = iss ?? issuer,
            NotBefore = now.AddHours(-2),
            IssuedAt = now.AddHours(-2),
            Expires = now + (expiresIn ?? TimeSpan.FromMinutes(5)),
            Claims = claims,
            SigningCredentials = credentials ?? Rs256,
        });
    }

    public void Trust(IServiceCollection services) =>
        services.PostConfigure<JwtBearerOptions>(JwtBearerDefaults.AuthenticationScheme, jwt =>
        {
            var configuration = new OpenIdConnectConfiguration { Issuer = issuer };
            configuration.SigningKeys.Add(Key);
            jwt.ConfigurationManager = new StaticConfigurationManager<OpenIdConnectConfiguration>(configuration);
        });

    public static async Task<AuthenticateResult> AuthenticateAsync(IServiceProvider provider, string token)
    {
        await using var scope = provider.CreateAsyncScope();
        var context = new DefaultHttpContext { RequestServices = scope.ServiceProvider };
        context.Request.Headers.Authorization = $"Bearer {token}";
        return await context.AuthenticateAsync();
    }

    private RsaSecurityKey Key => new(_rsa) { KeyId = "key-1" };

    public void Dispose() => _rsa.Dispose();
}
