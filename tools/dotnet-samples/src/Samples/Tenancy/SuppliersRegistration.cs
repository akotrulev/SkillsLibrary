using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;

namespace Samples.Tenancy;

public static class SuppliersRegistration
{
    public static IServiceCollection AddSuppliers(this IServiceCollection services, string connectionString)
    {
        services.TryAddSingleton(TimeProvider.System);
        services.AddScoped<CallerScope>();
        services.AddScoped<TenantGuard>();
        services.AddScoped<AuditInterceptor>();
        services.AddDbContext<SuppliersDbContext>((provider, options) => options
            .UseNpgsql(connectionString, npgsql => npgsql.EnableRetryOnFailure(maxRetryCount: 3))
            .AddInterceptors(provider.GetRequiredService<TenantGuard>(), provider.GetRequiredService<AuditInterceptor>()));

        services.AddScoped<SupplierQueries>();
        services.AddScoped<SupplierWriter>();
        services.AddSingleton<SupplierArchiving>();
        return services;
    }

    public static IServiceCollection AddSupplierRowSecurity(this IServiceCollection services)
    {
        services.AddScoped<TenantConnection>();
        return services.ConfigureDbContext<SuppliersDbContext>((provider, options) =>
            options.AddInterceptors(provider.GetRequiredService<TenantConnection>()));
    }
}
