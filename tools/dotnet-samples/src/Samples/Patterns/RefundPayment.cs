namespace Samples.Patterns;

public sealed record RefundPayment(Guid PaymentId, long AmountMinor, DateTimeOffset PaidAt);
