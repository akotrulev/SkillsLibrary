using Microsoft.Extensions.DependencyInjection;

namespace Samples.Patterns;

public static class OrdersOptionsRegistration
{
    public static IServiceCollection AddOrdersOptions(this IServiceCollection services)
    {
        services.AddOptions<OrdersOptions>()
            .BindConfiguration("Orders")
            .ValidateDataAnnotations()
            .ValidateOnStart();
        return services;
    }
}
