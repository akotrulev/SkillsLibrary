using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.Extensions.Options;
using Samples.Concurrency;

namespace Samples.Auth.Cognito;

public static class InventoryRegistration
{
    public static IServiceCollection AddInventory(this IServiceCollection services)
    {
        services.AddOptions<InventoryOptions>().BindConfiguration("Inventory").ValidateDataAnnotations().ValidateOnStart();
        services.TryAddSingleton(TimeProvider.System);
        services.AddSingleton<InventoryTokenProvider>();
        services.AddTransient<InventoryTokenHandler>();
        services.AddHttpClient<IInventoryClient, InventoryClient>((provider, client) =>
                client.BaseAddress = provider.GetRequiredService<IOptions<InventoryOptions>>().Value.BaseUrl)
            .AddHttpMessageHandler<InventoryTokenHandler>()
            .AddOutboundResilience();
        return services;
    }
}
