using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace Samples.Queries;

public sealed class AddressConfiguration : IEntityTypeConfiguration<Address>
{
    public void Configure(EntityTypeBuilder<Address> builder)
    {
        builder.ToTable("addresses");
        builder.HasKey(a => a.Id);
        builder.Property(a => a.Id).HasColumnName("id").ValueGeneratedNever();
        builder.Property(a => a.CustomerId).HasColumnName("customer_id");
        builder.Property(a => a.City).HasColumnName("city");
        builder.HasIndex(a => a.CustomerId).HasDatabaseName("idx_addresses_customer_id");
    }
}
