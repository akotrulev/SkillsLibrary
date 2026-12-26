using Shop.Modules.Orders;

namespace Shop.Modules.Billing.Internal;

internal sealed class BillingApi(IOrdersApi orders) : IBillingApi
{
    public async Task<bool> CanInvoiceAsync(Guid orderId, CancellationToken ct) =>
        await orders.TotalMinorAsync(orderId, ct) > 0;
}
