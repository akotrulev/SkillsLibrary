using Microsoft.Extensions.DependencyInjection;

namespace Samples.Patterns;

public static class PaymentsRegistration
{
    public static IServiceCollection AddPayments(this IServiceCollection services)
    {
        services.AddScoped<ICommandHandler<RefundPayment, RefundResult>, RefundPaymentHandler>();
        services.Decorate(typeof(ICommandHandler<,>), typeof(LoggingHandler<,>));
        return services;
    }
}
