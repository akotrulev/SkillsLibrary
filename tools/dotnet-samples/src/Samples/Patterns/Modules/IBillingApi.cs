namespace Shop.Modules.Billing;

public interface IBillingApi
{
    Task<bool> CanInvoiceAsync(Guid orderId, CancellationToken ct);
}
