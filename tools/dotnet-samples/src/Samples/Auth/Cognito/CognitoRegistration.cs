using System.Security.Claims;
using Microsoft.AspNetCore.Authentication.JwtBearer;
using Microsoft.AspNetCore.Authorization;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;
using Microsoft.IdentityModel.Tokens;

namespace Samples.Auth.Cognito;

public static class CognitoRegistration
{
    public static IServiceCollection AddCognitoApi(this IServiceCollection services)
    {
        services.AddOptions<CognitoOptions>()
            .BindConfiguration("Cognito")
            .ValidateDataAnnotations()
            .Validate(
                cognito => cognito.AllowedClientIds is { Length: > 0 } ids && !ids.Any(string.IsNullOrWhiteSpace),
                "Cognito:AllowedClientIds must name at least one app client, and none may be blank.")
            .ValidateOnStart();

        services.AddAuthentication(JwtBearerDefaults.AuthenticationScheme).AddJwtBearer();
        services.AddOptions<JwtBearerOptions>(JwtBearerDefaults.AuthenticationScheme)
            .Configure<IOptions<CognitoOptions>>((jwt, cognito) =>
            {
                jwt.Authority = cognito.Value.Issuer;
                jwt.MapInboundClaims = false;
                jwt.TokenValidationParameters.ValidateAudience = false;
                jwt.TokenValidationParameters.ValidAlgorithms = [SecurityAlgorithms.RsaSha256];
                jwt.TokenValidationParameters.ClockSkew = TimeSpan.FromSeconds(30);
                jwt.TokenValidationParameters.NameClaimType = "username";
                jwt.TokenValidationParameters.RoleClaimType = "cognito:groups";
                jwt.Events = new JwtBearerEvents
                {
                    OnTokenValidated = context =>
                    {
                        if (context.Principal?.FindFirstValue("token_use") != "access")
                            context.Fail("The token is not an access token.");
                        else if (!cognito.Value.AllowedClientIds.Contains(context.Principal.FindFirstValue("client_id")))
                            context.Fail("The token belongs to a client that is not allowed.");
                        return Task.CompletedTask;
                    },
                };
            });

        services.AddAuthorizationBuilder()
            .SetFallbackPolicy(new AuthorizationPolicyBuilder().RequireAuthenticatedUser().Build())
            .AddPolicy("stock:read", policy => policy.RequireScope("https://api.yourco.com/stock.read"))
            .AddPolicy("stock:write", policy => policy.RequireScope("https://api.yourco.com/stock.write"))
            .AddPolicy("admins", policy => policy.RequireRole("Admins"));
        return services;
    }

    private static AuthorizationPolicyBuilder RequireScope(this AuthorizationPolicyBuilder policy, string scope) =>
        policy.RequireAssertion(context => context.User.FindFirstValue("scope")?.Split(' ').Contains(scope) == true);
}
