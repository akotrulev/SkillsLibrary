using System.Net.Http.Json;

namespace Samples.Api;

public sealed class QuotesClient(HttpClient http)
{
    public async Task<Quote> GetAsync(string currency, IEnumerable<Guid> productIds, CancellationToken ct)
    {
        var products = string.Join(',', productIds);
        return await http.GetFromJsonAsync<Quote>($"quotes/{Uri.EscapeDataString(currency)}?products={products}", ct)
            ?? throw new InvalidOperationException("The quotes service returned an empty body.");
    }
}
