using Microsoft.EntityFrameworkCore;

namespace Samples.Queries;

public sealed class PaymentDashboard(IDbContextFactory<BillingDbContext> contexts)
{
    public async Task<PaymentCounts> CountAsync(Guid customerId, CancellationToken ct)
    {
        var pending = CountAsync(customerId, PaymentStatus.Pending, ct);
        var paid = CountAsync(customerId, PaymentStatus.Paid, ct);
        await Task.WhenAll(pending, paid);
        return new PaymentCounts(await pending, await paid);
    }

    private async Task<int> CountAsync(Guid customerId, PaymentStatus status, CancellationToken ct)
    {
        await using var db = await contexts.CreateDbContextAsync(ct);
        return await db.Payments.CountAsync(p => p.CustomerId == customerId && p.Status == status, ct);
    }
}
