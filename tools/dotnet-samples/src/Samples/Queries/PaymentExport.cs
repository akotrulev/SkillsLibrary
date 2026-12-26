using Microsoft.EntityFrameworkCore;

namespace Samples.Queries;

public sealed class PaymentExport(BillingDbContext db)
{
    public async Task<int> WriteAsync(
        Guid customerId, DateTimeOffset from, DateTimeOffset to, TextWriter output, CancellationToken ct)
    {
        var rows = db.Payments.AsNoTracking()
            .Where(p => p.CustomerId == customerId && p.DueAt >= from && p.DueAt < to)
            .OrderBy(p => p.DueAt).ThenBy(p => p.Id)
            .Select(p => new { p.Reference, p.AmountMinor, p.Currency })
            .AsAsyncEnumerable();

        var written = 0;
        await foreach (var row in rows.WithCancellation(ct))
        {
            await output.WriteLineAsync($"{row.Reference};{row.AmountMinor};{row.Currency}");
            written++;
        }
        return written;
    }
}
