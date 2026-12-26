namespace Samples.Concurrency;

public sealed record BookingConfirmed(Guid BookingId, Guid CustomerId)
{
    public const string Name = "booking.confirmed";
}
