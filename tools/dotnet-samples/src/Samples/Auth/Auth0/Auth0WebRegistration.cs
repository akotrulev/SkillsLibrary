using Microsoft.AspNetCore.Authentication.Cookies;
using Microsoft.AspNetCore.Authentication.OpenIdConnect;
using Microsoft.AspNetCore.Authorization;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;
using Microsoft.IdentityModel.Protocols.OpenIdConnect;

namespace Samples.Auth.Auth0;

public static class Auth0WebRegistration
{
    public static IServiceCollection AddAuth0Web(this IServiceCollection services)
    {
        services.AddOptions<Auth0WebOptions>().BindConfiguration("Auth0Web").ValidateDataAnnotations().ValidateOnStart();

        services.AddAuthentication(options =>
            {
                options.DefaultScheme = CookieAuthenticationDefaults.AuthenticationScheme;
                options.DefaultChallengeScheme = OpenIdConnectDefaults.AuthenticationScheme;
            })
            .AddCookie()
            .AddOpenIdConnect();
        services.AddOptions<OpenIdConnectOptions>(OpenIdConnectDefaults.AuthenticationScheme)
            .Configure<IOptions<Auth0WebOptions>>((oidc, web) =>
            {
                oidc.Authority = $"https://{web.Value.Domain}/";
                oidc.ClientId = web.Value.ClientId;
                oidc.ClientSecret = web.Value.ClientSecret;
                oidc.ResponseType = OpenIdConnectResponseType.Code;
                oidc.MapInboundClaims = false;
                oidc.SaveTokens = true;
            });

        services.AddAuthorizationBuilder()
            .SetFallbackPolicy(new AuthorizationPolicyBuilder().RequireAuthenticatedUser().Build());
        return services;
    }
}
