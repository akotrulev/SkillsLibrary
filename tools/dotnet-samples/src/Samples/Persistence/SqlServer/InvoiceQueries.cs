namespace Samples.Persistence.SqlServer;

public static class InvoiceQueries
{
    public static IQueryable<Invoice> NextPage(
        this IQueryable<Invoice> invoices, Guid customerId, InvoiceCursor last, int take) =>
        invoices
            .Where(i => i.CustomerId == customerId
                && i.IssuedAt <= last.IssuedAt
                && (i.IssuedAt < last.IssuedAt || i.Id < last.Id))
            .OrderByDescending(i => i.IssuedAt).ThenByDescending(i => i.Id)
            .Take(take);
}
