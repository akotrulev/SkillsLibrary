using Microsoft.EntityFrameworkCore;

namespace Samples.Tenancy;

public sealed class SuppliersDbContext(DbContextOptions<SuppliersDbContext> options, CallerScope scope) : DbContext(options)
{
    public Guid TenantId => scope.Caller.TenantId;
    public DbSet<Supplier> Suppliers => Set<Supplier>();
    public DbSet<AuditEntry> Audit => Set<AuditEntry>();

    protected override void OnModelCreating(ModelBuilder modelBuilder) =>
        modelBuilder.ApplyConfigurationsFromAssembly(
            typeof(SuppliersDbContext).Assembly,
            type => type.Namespace == typeof(SuppliersDbContext).Namespace);

    protected override void ConfigureConventions(ModelConfigurationBuilder configurationBuilder) =>
        configurationBuilder.Properties<string>().HaveMaxLength(255);
}
