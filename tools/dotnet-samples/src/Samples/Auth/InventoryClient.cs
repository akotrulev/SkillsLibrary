using System.Net.Http.Json;

namespace Samples.Auth;

public sealed class InventoryClient(HttpClient http) : IInventoryClient
{
    public Task<int> CountInStockAsync(string sku, CancellationToken ct) =>
        http.GetFromJsonAsync<int>($"stock/{Uri.EscapeDataString(sku)}", ct);
}
