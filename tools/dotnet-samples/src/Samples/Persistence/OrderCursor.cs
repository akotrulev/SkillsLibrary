namespace Samples.Persistence;

public sealed record OrderCursor(DateTimeOffset PlacedAt, Guid Id);
