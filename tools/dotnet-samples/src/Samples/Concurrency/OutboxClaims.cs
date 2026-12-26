using Microsoft.EntityFrameworkCore;

namespace Samples.Concurrency;

public static class OutboxClaims
{
    public const int BatchSize = 20;
    private static readonly TimeSpan Lease = TimeSpan.FromMinutes(1);

    public static async Task<IReadOnlyList<OutboxMessage>> ClaimAsync(
        this DbSet<OutboxMessage> outbox, DateTimeOffset now, CancellationToken ct) =>
        await outbox.FromSql($"""
            WITH due AS MATERIALIZED (
                SELECT id FROM outbox
                WHERE sent_at IS NULL AND parked_at IS NULL AND next_attempt_at <= {now}
                ORDER BY next_attempt_at, id
                LIMIT {BatchSize}
                FOR UPDATE SKIP LOCKED
            )
            UPDATE outbox SET attempts = attempts + 1, next_attempt_at = {now + Lease}
            FROM due WHERE outbox.id = due.id
            RETURNING outbox.*
            """).AsNoTracking().ToListAsync(ct);
}
