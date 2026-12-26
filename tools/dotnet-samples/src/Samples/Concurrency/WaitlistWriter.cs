using Microsoft.EntityFrameworkCore;

namespace Samples.Concurrency;

public sealed class WaitlistWriter(BookingsDbContext db, TimeProvider clock)
{
    public async Task<WaitlistResult> JoinAsync(Guid sessionId, Guid customerId, CancellationToken ct)
    {
        var strategy = db.Database.CreateExecutionStrategy();
        return await strategy.ExecuteAsync(async token =>
        {
            db.ChangeTracker.Clear();
            await using var transaction = await db.Database.BeginTransactionAsync(token);
            var session = await db.Sessions
                .FromSql($"SELECT * FROM sessions WHERE id = {sessionId} FOR UPDATE")
                .AsNoTracking()
                .SingleOrDefaultAsync(token);
            if (session is null) return WaitlistResult.SessionNotFound;

            var waiting = db.Waitlist.Where(e => e.SessionId == sessionId);
            if (await waiting.AnyAsync(e => e.CustomerId == customerId, token)) return WaitlistResult.Joined;
            if (await waiting.CountAsync(token) >= session.WaitlistLimit) return WaitlistResult.Full;

            db.Waitlist.Add(new WaitlistEntry { SessionId = sessionId, CustomerId = customerId, JoinedAt = clock.GetUtcNow() });
            await db.SaveChangesAsync(token);
            await transaction.CommitAsync(token);
            return WaitlistResult.Joined;
        }, ct);
    }
}
