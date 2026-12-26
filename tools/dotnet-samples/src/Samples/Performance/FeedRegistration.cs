using Microsoft.Extensions.DependencyInjection;

namespace Samples.Performance;

public static class FeedRegistration
{
    public static IServiceCollection AddPaymentFeed(this IServiceCollection services)
    {
        services.AddSingleton<PaymentFeed>();
        services.ConfigureHttpJsonOptions(options =>
            options.SerializerOptions.TypeInfoResolverChain.Insert(0, FeedJson.Default));
        return services;
    }
}
