using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using Samples.MoneyAndTime;

namespace Samples.Tenancy;

public sealed class SupplierConfiguration : IEntityTypeConfiguration<Supplier>
{
    private readonly SuppliersDbContext _db = null!;

    public void Configure(EntityTypeBuilder<Supplier> builder)
    {
        builder.ToTable("suppliers");
        builder.HasKey(s => s.Id);
        builder.Property(s => s.Id).HasColumnName("id").ValueGeneratedNever();
        builder.Property(s => s.TenantId).HasColumnName("tenant_id").IsConcurrencyToken();
        builder.Property(s => s.Name).HasColumnName("name");
        builder.Property(s => s.Iban).HasColumnName("iban").HasMaxLength(34);
        builder.Property(s => s.PaymentDays).HasColumnName("payment_days");
        builder.HasMoney(s => s.CreditLimit, "credit_limit");
        builder.Property(s => s.ArchivedAt).HasColumnName("archived_at");
        builder.Property(s => s.Version).IsRowVersion();

        builder.HasQueryFilter(SupplierFilters.Tenant, s => s.TenantId == _db.TenantId);
        builder.HasQueryFilter(SupplierFilters.NotArchived, s => s.ArchivedAt == null);

        builder.HasIndex(s => new { s.TenantId, s.Name })
            .IsUnique()
            .HasFilter("archived_at IS NULL")
            .HasDatabaseName("ux_suppliers_tenant_id_name");
    }
}
