namespace Shop.Modules.Orders;

public interface IOrdersApi
{
    Task<long?> TotalMinorAsync(Guid orderId, CancellationToken ct);
}
