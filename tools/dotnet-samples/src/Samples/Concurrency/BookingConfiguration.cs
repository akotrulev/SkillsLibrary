using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace Samples.Concurrency;

public sealed class BookingConfiguration : IEntityTypeConfiguration<Booking>
{
    public const string OneBookingPerSeat = "ux_bookings_session_id_seat";

    public void Configure(EntityTypeBuilder<Booking> builder)
    {
        builder.ToTable("bookings");
        builder.HasKey(b => b.Id);
        builder.Property(b => b.Id).HasColumnName("id").ValueGeneratedNever();
        builder.Property(b => b.SessionId).HasColumnName("session_id");
        builder.Property(b => b.CustomerId).HasColumnName("customer_id");
        builder.Property(b => b.Seat).HasColumnName("seat");
        builder.Property(b => b.BookedAt).HasColumnName("booked_at");
        builder.HasOne<Session>().WithMany().HasForeignKey(b => b.SessionId).OnDelete(DeleteBehavior.Restrict);

        builder.HasIndex(b => new { b.SessionId, b.Seat }).IsUnique().HasDatabaseName(OneBookingPerSeat);
    }
}
