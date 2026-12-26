using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace Samples.Queries;

public sealed class PaymentConfiguration : IEntityTypeConfiguration<Payment>
{
    public void Configure(EntityTypeBuilder<Payment> builder)
    {
        builder.ToTable("payments");
        builder.HasKey(p => p.Id);
        builder.Property(p => p.Id).HasColumnName("id").ValueGeneratedNever();
        builder.Property(p => p.CustomerId).HasColumnName("customer_id");
        builder.Property(p => p.Reference).HasColumnName("reference");
        builder.Property(p => p.Currency).HasColumnName("currency").HasMaxLength(3);
        builder.Property(p => p.AmountMinor).HasColumnName("amount_minor");
        builder.Property(p => p.DueAt).HasColumnName("due_at");
        builder.Property(p => p.Status).HasColumnName("status").HasConversion<string>().HasMaxLength(20);

        builder.HasIndex(p => p.Reference)
            .IsUnique()
            .HasDatabaseName("ux_payments_reference");

        builder.HasIndex(p => new { p.CustomerId, p.DueAt, p.Id })
            .IsDescending(false, true, true)
            .IncludeProperties(p => new { p.AmountMinor, p.Currency })
            .HasDatabaseName("idx_payments_customer_id_due_at_id");

        builder.HasIndex(p => new { p.DueAt, p.Id })
            .HasFilter("status = 'Pending'")
            .IsCreatedConcurrently()
            .HasDatabaseName("idx_payments_pending_due_at_id");
    }
}
