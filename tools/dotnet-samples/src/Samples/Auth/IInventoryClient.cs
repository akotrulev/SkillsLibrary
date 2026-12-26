namespace Samples.Auth;

public interface IInventoryClient
{
    Task<int> CountInStockAsync(string sku, CancellationToken ct);
}
