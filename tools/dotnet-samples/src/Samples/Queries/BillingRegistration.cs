using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace Samples.Queries;

public static class BillingRegistration
{
    public static IServiceCollection AddBillingPersistence(this IServiceCollection services, string connectionString) =>
        services.AddDbContextFactory<BillingDbContext>(options => options.UseNpgsql(connectionString));
}
