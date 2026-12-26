using Samples.Persistence;

namespace Samples.UnitTesting;

public sealed record OrderDto(
    Guid Id, Guid CustomerId, string Status, string Currency, long TotalMinor, DateTimeOffset PlacedAt, IReadOnlyList<OrderLineItem> Lines);
