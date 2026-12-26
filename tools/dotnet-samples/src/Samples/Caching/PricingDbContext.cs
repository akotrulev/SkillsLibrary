using Microsoft.EntityFrameworkCore;

namespace Samples.Caching;

public sealed class PricingDbContext(DbContextOptions<PricingDbContext> options) : DbContext(options)
{
    public DbSet<Price> Prices => Set<Price>();

    protected override void OnModelCreating(ModelBuilder modelBuilder) =>
        modelBuilder.ApplyConfigurationsFromAssembly(
            typeof(PricingDbContext).Assembly,
            type => type.Namespace == typeof(PricingDbContext).Namespace);
}
