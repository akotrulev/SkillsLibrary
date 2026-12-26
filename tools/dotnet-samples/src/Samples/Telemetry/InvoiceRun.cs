using Microsoft.Extensions.Logging;

namespace Samples.Telemetry;

public sealed class InvoiceRun(IInvoiceSender sender, ILogger<InvoiceRun> logger)
{
    public async Task SendAllAsync(Guid tenantId, IReadOnlyList<Guid> orderIds, CancellationToken ct)
    {
        using var scope = logger.BeginScope(new Dictionary<string, object> { ["TenantId"] = tenantId });
        var sent = 0;
        foreach (var orderId in orderIds)
        {
            try
            {
                await sender.SendAsync(orderId, ct);
                sent++;
            }
            catch (HttpRequestException ex)
            {
                logger.LogError(ex, "Invoice for order {OrderId} was not sent", orderId);
            }
        }

        logger.LogInformation("Sent {SentCount} of {OrderCount} invoices", sent, orderIds.Count);
    }
}
