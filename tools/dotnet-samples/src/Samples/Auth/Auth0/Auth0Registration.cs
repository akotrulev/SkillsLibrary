using Microsoft.AspNetCore.Authentication.JwtBearer;
using Microsoft.AspNetCore.Authorization;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;
using Microsoft.IdentityModel.Tokens;

namespace Samples.Auth.Auth0;

public static class Auth0Registration
{
    public static IServiceCollection AddAuth0Api(this IServiceCollection services)
    {
        services.AddOptions<Auth0Options>().BindConfiguration("Auth0").ValidateDataAnnotations().ValidateOnStart();

        services.AddAuthentication(JwtBearerDefaults.AuthenticationScheme).AddJwtBearer();
        services.AddOptions<JwtBearerOptions>(JwtBearerDefaults.AuthenticationScheme)
            .Configure<IOptions<Auth0Options>>((jwt, auth0) =>
            {
                jwt.Authority = $"https://{auth0.Value.Domain}/";
                jwt.Audience = auth0.Value.Audience;
                jwt.MapInboundClaims = false;
                jwt.TokenValidationParameters.ValidAlgorithms = [SecurityAlgorithms.RsaSha256];
                jwt.TokenValidationParameters.ClockSkew = TimeSpan.FromSeconds(30);
                jwt.TokenValidationParameters.NameClaimType = "sub";
            });

        services.AddAuthorizationBuilder()
            .SetFallbackPolicy(new AuthorizationPolicyBuilder().RequireAuthenticatedUser().Build())
            .AddPolicy("stock:read", policy => policy.RequireClaim("permissions", "stock:read"))
            .AddPolicy("stock:write", policy => policy.RequireClaim("permissions", "stock:write"));
        return services;
    }
}
