namespace Samples.Api;

public sealed record Quote(decimal ExchangeRate, IReadOnlyDictionary<Guid, long> PricesMinor);
