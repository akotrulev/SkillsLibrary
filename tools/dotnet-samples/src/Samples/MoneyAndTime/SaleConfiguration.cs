using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace Samples.MoneyAndTime;

public sealed class SaleConfiguration : IEntityTypeConfiguration<Sale>
{
    public void Configure(EntityTypeBuilder<Sale> builder)
    {
        builder.ToTable("sales");
        builder.HasKey(s => s.Id);
        builder.Property(s => s.Id).HasColumnName("id").ValueGeneratedNever();
        builder.HasMoney(s => s.Price, "price");
        builder.Property(s => s.SoldAt).HasColumnName("sold_at");
        builder.Property(s => s.DueOn).HasColumnName("due_on");

        builder.HasIndex(s => s.SoldAt).HasDatabaseName("idx_sales_sold_at");
    }
}
