using Samples.Persistence;

namespace Samples.Patterns;

public sealed record PlaceOrder(
    Guid CustomerId, string Currency, decimal ExchangeRate, IReadOnlyCollection<NewOrderLine> Lines);
