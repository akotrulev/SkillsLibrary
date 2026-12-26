using Microsoft.EntityFrameworkCore;
using Npgsql;

namespace Samples.Concurrency;

public sealed class BookSeatHandler(BookingsDbContext db, TimeProvider clock)
{
    public async Task<BookSeatResult> HandleAsync(BookSeat command, string key, CancellationToken ct)
    {
        if (await FindEarlierAsync(command, key, ct) is { } earlier) return earlier;

        var now = clock.GetUtcNow();
        var booking = Booking.Of(command, now);
        db.Bookings.Add(booking);
        db.IdempotencyKeys.Add(new IdempotencyKey
        {
            CustomerId = command.CustomerId,
            Key = key,
            RequestHash = IdempotencyKey.HashOf(command),
            BookingId = booking.Id,
            CreatedAt = now,
        });
        db.Outbox.Add(OutboxMessage.Of(BookingConfirmed.Name, new BookingConfirmed(booking.Id, booking.CustomerId), now));

        try
        {
            await db.SaveChangesAsync(ct);
            return new BookSeatResult(BookSeatOutcome.Booked, booking.Id);
        }
        catch (DbUpdateException ex) when (ex.InnerException is PostgresException { SqlState: PostgresErrorCodes.UniqueViolation } violation)
        {
            db.ChangeTracker.Clear();
            if (await FindEarlierAsync(command, key, ct) is { } winner) return winner;
            if (violation.ConstraintName == BookingConfiguration.OneBookingPerSeat)
                return new BookSeatResult(BookSeatOutcome.SeatTaken);
            throw;
        }
    }

    private async Task<BookSeatResult?> FindEarlierAsync(BookSeat command, string key, CancellationToken ct)
    {
        var stored = await db.IdempotencyKeys.AsNoTracking()
            .SingleOrDefaultAsync(k => k.CustomerId == command.CustomerId && k.Key == key, ct);
        if (stored is null) return null;
        return stored.RequestHash == IdempotencyKey.HashOf(command)
            ? new BookSeatResult(BookSeatOutcome.Booked, stored.BookingId)
            : new BookSeatResult(BookSeatOutcome.KeyUsedForAnotherRequest);
    }
}
