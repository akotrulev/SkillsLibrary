using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace Samples.Queries;

public sealed class ContactConfiguration : IEntityTypeConfiguration<Contact>
{
    public void Configure(EntityTypeBuilder<Contact> builder)
    {
        builder.ToTable("contacts");
        builder.HasKey(c => c.Id);
        builder.Property(c => c.Id).HasColumnName("id").ValueGeneratedNever();
        builder.Property(c => c.CustomerId).HasColumnName("customer_id");
        builder.Property(c => c.Phone).HasColumnName("phone");
        builder.HasIndex(c => c.CustomerId).HasDatabaseName("idx_contacts_customer_id");
    }
}
