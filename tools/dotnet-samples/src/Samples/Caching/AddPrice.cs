namespace Samples.Caching;

public sealed record AddPrice(Guid TenantId, string Sku, string Currency, long AmountMinor);
