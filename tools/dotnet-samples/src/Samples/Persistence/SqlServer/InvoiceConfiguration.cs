using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace Samples.Persistence.SqlServer;

public sealed class InvoiceConfiguration : IEntityTypeConfiguration<Invoice>
{
    public void Configure(EntityTypeBuilder<Invoice> builder)
    {
        builder.ToTable("invoices");
        builder.HasKey(i => i.Id);
        builder.Property(i => i.Id).HasColumnName("id");
        builder.Property(i => i.CustomerId).HasColumnName("customer_id");
        builder.Property(i => i.IssuedAt).HasColumnName("issued_at");
        builder.Property(i => i.Version).HasColumnName("version").IsRowVersion();
        builder.HasIndex(i => new { i.CustomerId, i.IssuedAt, i.Id })
            .IsDescending(false, true, true)
            .HasDatabaseName("idx_invoices_customer_id_issued_at_id");
    }
}
