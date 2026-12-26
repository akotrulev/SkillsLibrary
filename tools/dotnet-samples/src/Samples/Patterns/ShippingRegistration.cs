using Microsoft.Extensions.DependencyInjection;

namespace Samples.Patterns;

public static class ShippingRegistration
{
    public static IServiceCollection AddShipping(this IServiceCollection services)
    {
        services.AddSingleton<IShippingStrategy, StandardShipping>();
        services.AddSingleton<IShippingStrategy, ExpressShipping>();
        services.AddSingleton<ShippingQuotes>();
        return services;
    }
}
