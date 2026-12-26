using Microsoft.EntityFrameworkCore;

namespace Samples.Queries;

public static class PaymentQueries
{
    private const int MaxPageSize = 100;

    public static IQueryable<PaymentItem> LatestOf(this IQueryable<Payment> payments, Guid customerId, int take) =>
        payments
            .Where(p => p.CustomerId == customerId)
            .OrderByDescending(p => p.DueAt).ThenByDescending(p => p.Id)
            .Take(Math.Clamp(take, 1, MaxPageSize))
            .Select(p => new PaymentItem(p.Id, p.AmountMinor, p.Currency, p.DueAt));

    public static IQueryable<PaymentItem> PendingDueBy(this IQueryable<Payment> payments, DateTimeOffset dueBy, int take) =>
        payments
            .TagWith("Payments pending and due")
            .Where(p => p.Status == PaymentStatus.Pending && p.DueAt <= dueBy)
            .OrderBy(p => p.DueAt).ThenBy(p => p.Id)
            .Take(Math.Clamp(take, 1, MaxPageSize))
            .Select(p => new PaymentItem(p.Id, p.AmountMinor, p.Currency, p.DueAt));
}
