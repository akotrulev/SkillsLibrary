namespace Samples.Concurrency;

public sealed record BookSeatResult(BookSeatOutcome Outcome, Guid? BookingId = null);
