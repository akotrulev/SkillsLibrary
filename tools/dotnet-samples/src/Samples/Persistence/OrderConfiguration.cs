using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace Samples.Persistence;

public sealed class OrderConfiguration : IEntityTypeConfiguration<Order>
{
    public void Configure(EntityTypeBuilder<Order> builder)
    {
        builder.ToTable("orders", table =>
            table.HasCheckConstraint("ck_orders_status", "status IN ('Pending', 'Paid', 'Cancelled')"));

        builder.HasKey(o => o.Id);
        builder.Property(o => o.Id).HasColumnName("id").ValueGeneratedNever();
        builder.Property(o => o.CustomerId).HasColumnName("customer_id");
        builder.Property(o => o.Currency).HasColumnName("currency").HasMaxLength(3);
        builder.Property(o => o.ExchangeRate).HasColumnName("exchange_rate").HasPrecision(18, 8);
        builder.Property(o => o.TotalMinor).HasColumnName("total_minor");
        builder.Property(o => o.PlacedAt).HasColumnName("placed_at");
        builder.Property(o => o.Status).HasColumnName("status").HasConversion<string>().HasMaxLength(20);
        builder.Property(o => o.Version).IsRowVersion();

        builder.HasMany(o => o.Lines).WithOne().HasForeignKey(l => l.OrderId).OnDelete(DeleteBehavior.Cascade);

        builder.HasIndex(o => new { o.CustomerId, o.PlacedAt, o.Id })
            .IsDescending(false, true, true)
            .HasDatabaseName("idx_orders_customer_id_placed_at_id");
    }
}
