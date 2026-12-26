using Microsoft.EntityFrameworkCore;

namespace Samples.Queries;

public sealed class PaymentReport(BillingDbContext db)
{
    public IQueryable<DailyTotal> PerDay(Guid customerId, string currency, DateTimeOffset from) =>
        db.Database.SqlQuery<DailyTotal>($"""
            SELECT day AS "Day", total AS "TotalMinor", (sum(total) OVER (ORDER BY day))::bigint AS "RunningMinor"
            FROM (
                SELECT (due_at AT TIME ZONE 'UTC')::date AS day, sum(amount_minor)::bigint AS total
                FROM payments
                WHERE customer_id = {customerId} AND currency = {currency} AND due_at >= {from}
                GROUP BY 1
            ) AS days
            ORDER BY day
            LIMIT 366
            """);
}
