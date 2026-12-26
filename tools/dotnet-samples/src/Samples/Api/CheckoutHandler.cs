using Samples.Patterns;
using Samples.Persistence;

namespace Samples.Api;

/// <summary>Prices the order on the server. Returns null when a product has no price, and then stores nothing.</summary>
public sealed class CheckoutHandler(QuotesClient quotes, PlaceOrderHandler orders)
{
    public async Task<Guid?> HandleAsync(Guid customerId, PlaceOrderRequest request, CancellationToken ct)
    {
        var quote = await quotes.GetAsync(request.Currency, request.Lines.Select(line => line.ProductId).Distinct(), ct);
        if (!request.Lines.All(line => quote.PricesMinor.ContainsKey(line.ProductId))) return null;

        var lines = request.Lines
            .Select(line => new NewOrderLine(line.ProductId, line.Quantity, quote.PricesMinor[line.ProductId]))
            .ToList();
        return await orders.HandleAsync(new PlaceOrder(customerId, request.Currency, quote.ExchangeRate, lines), ct);
    }
}
