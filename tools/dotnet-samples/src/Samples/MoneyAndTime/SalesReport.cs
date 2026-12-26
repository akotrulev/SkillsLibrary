using Microsoft.EntityFrameworkCore;

namespace Samples.MoneyAndTime;

public sealed class SalesReport(SalesDbContext db, BusinessCalendar calendar)
{
    public async Task<IReadOnlyList<Money>> TotalsOfAsync(DateOnly day, CancellationToken ct)
    {
        var (start, end) = calendar.BoundsOf(day);
        var totals = await db.Sales
            .Where(s => s.SoldAt >= start && s.SoldAt < end)
            .GroupBy(s => s.Price.Currency)
            .Select(sales => new { Currency = sales.Key, Minor = sales.Sum(s => s.Price.Minor) })
            .ToListAsync(ct);
        return [.. totals.Select(total => Money.OfMinor(total.Minor, total.Currency))];
    }
}
