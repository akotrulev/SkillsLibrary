namespace Samples.Persistence;

public sealed record OrderListItem(Guid Id, OrderStatus Status, long TotalMinor, string Currency, DateTimeOffset PlacedAt);
