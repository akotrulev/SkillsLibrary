using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace Samples.Queries;

public sealed class CustomerConfiguration : IEntityTypeConfiguration<Customer>
{
    public void Configure(EntityTypeBuilder<Customer> builder)
    {
        builder.ToTable("customers");
        builder.HasKey(c => c.Id);
        builder.Property(c => c.Id).HasColumnName("id").ValueGeneratedNever();
        builder.Property(c => c.Email).HasColumnName("email");
        builder.Property(c => c.DeletedAt).HasColumnName("deleted_at");

        builder.HasMany(c => c.Addresses).WithOne().HasForeignKey(a => a.CustomerId).OnDelete(DeleteBehavior.Cascade);
        builder.HasMany(c => c.Contacts).WithOne().HasForeignKey(c => c.CustomerId).OnDelete(DeleteBehavior.Cascade);

        builder.HasQueryFilter(BillingFilters.NotDeleted, c => c.DeletedAt == null);

        builder.HasIndex(c => c.Email)
            .IsUnique()
            .HasFilter("deleted_at IS NULL")
            .HasDatabaseName("ux_customers_email");

        builder.HasIndex(c => new { c.DeletedAt, c.Id })
            .HasFilter("deleted_at IS NOT NULL")
            .HasDatabaseName("idx_customers_deleted_at_id");
    }
}
