namespace Samples.Concurrency;

public sealed class Booking
{
    private Booking() { }

    public required Guid Id { get; init; }
    public required Guid SessionId { get; init; }
    public required Guid CustomerId { get; init; }
    public required int Seat { get; init; }
    public required DateTimeOffset BookedAt { get; init; }

    public static Booking Of(BookSeat command, DateTimeOffset now) => new()
    {
        Id = Guid.CreateVersion7(now),
        SessionId = command.SessionId,
        CustomerId = command.CustomerId,
        Seat = command.Seat,
        BookedAt = now,
    };
}
