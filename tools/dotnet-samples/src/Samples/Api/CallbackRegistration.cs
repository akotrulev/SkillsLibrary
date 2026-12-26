using Microsoft.Extensions.DependencyInjection;

namespace Samples.Api;

public static class CallbackRegistration
{
    public static IServiceCollection AddCallbacks(this IServiceCollection services)
    {
        services.AddOptions<CallbackOptions>().BindConfiguration("Callbacks").ValidateDataAnnotations().ValidateOnStart();
        services.AddHttpClient<CallbackSender>(client => client.Timeout = TimeSpan.FromSeconds(5))
            .ConfigurePrimaryHttpMessageHandler(PublicConnection.NewHandler);
        return services;
    }
}
