using Microsoft.AspNetCore.Authorization;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;
using Samples.Patterns;
using Samples.Persistence;

namespace Samples.Api;

public static class OrdersModule
{
    public static IServiceCollection AddOrders(this IServiceCollection services, string database)
    {
        services.AddOrdersPersistence(database);
        services.AddHealthChecks().AddDbContextCheck<OrdersDbContext>("orders-database", tags: ["ready"]);

        services.AddOptions<QuotesOptions>()
            .BindConfiguration("Quotes")
            .Validate(quotes => quotes.BaseUrl is { IsAbsoluteUri: true, Scheme: "https" }, "Quotes:BaseUrl is not an https address.")
            .ValidateOnStart();
        services.AddHttpClient<QuotesClient>((provider, client) =>
        {
            client.BaseAddress = provider.GetRequiredService<IOptions<QuotesOptions>>().Value.BaseUrl;
            client.Timeout = TimeSpan.FromSeconds(3);
        });

        services.AddScoped<OrderQueries>();
        services.AddScoped<GetOrderHandler>();
        services.AddScoped<PlaceOrderHandler>();
        services.AddScoped<CheckoutHandler>();

        services.AddAuthorizationBuilder()
            .AddPolicy(OrdersPermissions.Read, policy => policy.RequireOrdersPermission(OrdersPermissions.Read))
            .AddPolicy(OrdersPermissions.Write, policy => policy.RequireOrdersPermission(OrdersPermissions.Write));
        return services;
    }

    private static void RequireOrdersPermission(this AuthorizationPolicyBuilder policy, string permission) =>
        policy.RequireClaim("permissions", permission).RequireClaim(CustomerIdentity.Claim);
}
