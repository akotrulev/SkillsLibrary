namespace Samples.Queries;

public sealed record PaymentItem(Guid Id, long AmountMinor, string Currency, DateTimeOffset DueAt);
