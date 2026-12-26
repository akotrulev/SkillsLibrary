using Microsoft.EntityFrameworkCore;

namespace Samples.Concurrency;

public sealed class JobLeases(BookingsDbContext db, TimeProvider clock)
{
    public async Task<bool> TryTakeAsync(string job, Guid holder, TimeSpan duration, CancellationToken ct)
    {
        var now = clock.GetUtcNow();
        return await db.Database.ExecuteSqlAsync($"""
            INSERT INTO job_leases AS lease (name, holder, expires_at)
            VALUES ({job}, {holder}, {now + duration})
            ON CONFLICT (name) DO UPDATE SET holder = EXCLUDED.holder, expires_at = EXCLUDED.expires_at
            WHERE lease.holder = EXCLUDED.holder OR lease.expires_at <= {now}
            """, ct) == 1;
    }

    public Task ReleaseAsync(string job, Guid holder, CancellationToken ct) =>
        db.JobLeases.Where(l => l.Name == job && l.Holder == holder).ExecuteDeleteAsync(ct);
}
