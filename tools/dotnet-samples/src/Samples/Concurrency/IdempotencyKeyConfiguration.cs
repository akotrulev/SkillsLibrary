using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace Samples.Concurrency;

public sealed class IdempotencyKeyConfiguration : IEntityTypeConfiguration<IdempotencyKey>
{
    public void Configure(EntityTypeBuilder<IdempotencyKey> builder)
    {
        builder.ToTable("idempotency_keys");
        builder.HasKey(k => new { k.CustomerId, k.Key }).HasName("pk_idempotency_keys");
        builder.Property(k => k.CustomerId).HasColumnName("customer_id");
        builder.Property(k => k.Key).HasColumnName("key").HasMaxLength(100);
        builder.Property(k => k.RequestHash).HasColumnName("request_hash").HasMaxLength(64);
        builder.Property(k => k.BookingId).HasColumnName("booking_id");
        builder.Property(k => k.CreatedAt).HasColumnName("created_at");
    }
}
