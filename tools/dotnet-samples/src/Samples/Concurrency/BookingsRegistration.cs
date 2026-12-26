using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;

namespace Samples.Concurrency;

public static class BookingsRegistration
{
    public static IServiceCollection AddBookings(this IServiceCollection services, string connectionString)
    {
        services.TryAddSingleton(TimeProvider.System);
        services.AddDbContext<BookingsDbContext>(options =>
            options.UseNpgsql(connectionString, npgsql => npgsql.EnableRetryOnFailure(maxRetryCount: 3)));
        services.AddScoped<BookSeatHandler>();
        services.AddScoped<WaitlistWriter>();
        services.AddScoped<BookingPointsConsumer>();
        services.AddScoped<JobLeases>();

        services.AddSingleton<OutboxMetrics>();
        services.AddScoped<OutboxDispatcher>();
        services.AddHostedService<OutboxWorker>();

        services.AddSingleton<ReminderQueue>();
        services.AddHostedService<ReminderWorker>();
        return services;
    }
}
