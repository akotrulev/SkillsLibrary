namespace Samples.Concurrency;

public sealed record BookSeat(Guid SessionId, Guid CustomerId, int Seat);
