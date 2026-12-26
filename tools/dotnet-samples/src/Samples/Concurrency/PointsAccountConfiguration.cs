using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace Samples.Concurrency;

public sealed class PointsAccountConfiguration : IEntityTypeConfiguration<PointsAccount>
{
    public void Configure(EntityTypeBuilder<PointsAccount> builder)
    {
        builder.ToTable("points_accounts");
        builder.HasKey(a => a.CustomerId);
        builder.Property(a => a.CustomerId).HasColumnName("customer_id").ValueGeneratedNever();
        builder.Property(a => a.Points).HasColumnName("points");
    }
}
