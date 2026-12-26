using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace Samples.Concurrency;

public sealed class InboxMessageConfiguration : IEntityTypeConfiguration<InboxMessage>
{
    public void Configure(EntityTypeBuilder<InboxMessage> builder)
    {
        builder.ToTable("inbox");
        builder.HasKey(m => new { m.Consumer, m.MessageId }).HasName("pk_inbox");
        builder.Property(m => m.Consumer).HasColumnName("consumer").HasMaxLength(100);
        builder.Property(m => m.MessageId).HasColumnName("message_id");
        builder.Property(m => m.ReceivedAt).HasColumnName("received_at");
    }
}
