using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace Samples.Tenancy;

public sealed class AuditEntryConfiguration : IEntityTypeConfiguration<AuditEntry>
{
    private readonly SuppliersDbContext _db = null!;

    public void Configure(EntityTypeBuilder<AuditEntry> builder)
    {
        builder.ToTable("audit_log");
        builder.HasKey(a => a.Id);
        builder.Property(a => a.Id).HasColumnName("id").ValueGeneratedNever();
        builder.Property(a => a.TenantId).HasColumnName("tenant_id");
        builder.Property(a => a.Actor).HasColumnName("actor");
        builder.Property(a => a.At).HasColumnName("at");
        builder.Property(a => a.Action).HasColumnName("action").HasMaxLength(20);
        builder.Property(a => a.Subject).HasColumnName("subject").HasMaxLength(63);
        builder.Property(a => a.SubjectId).HasColumnName("subject_id");
        builder.Property(a => a.Changes).HasColumnName("changes").HasColumnType("jsonb");

        builder.HasQueryFilter(SupplierFilters.Tenant, a => a.TenantId == _db.TenantId);

        builder.HasIndex(a => new { a.TenantId, a.Subject, a.SubjectId, a.At, a.Id })
            .IsDescending(false, false, false, true, true)
            .HasDatabaseName("idx_audit_log_tenant_id_subject_at_id");
    }
}
