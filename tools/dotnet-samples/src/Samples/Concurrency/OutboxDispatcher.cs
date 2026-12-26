using System.Diagnostics;
using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;
using Samples.Telemetry;

namespace Samples.Concurrency;

public sealed class OutboxDispatcher(
    BookingsDbContext db, IMessagePublisher publisher, OutboxMetrics metrics, TimeProvider clock, ILogger<OutboxDispatcher> logger)
{
    public const int MaxAttempts = 10;
    private static readonly TimeSpan PublishTimeout = TimeSpan.FromSeconds(2);

    public async Task<int> DispatchAsync(CancellationToken ct)
    {
        var claimed = await db.Outbox.ClaimAsync(clock.GetUtcNow(), ct);
        foreach (var message in claimed)
            await DispatchAsync(message, ct);
        return claimed.Count;
    }

    private async Task DispatchAsync(OutboxMessage message, CancellationToken ct)
    {
        if (message.Attempts > MaxAttempts)
        {
            await RecordFailureAsync(message, "The process stopped during the last attempt", ct);
            return;
        }

        var headers = JsonSerializer.Deserialize<Dictionary<string, string>>(message.Headers) ?? [];
        using var activity = BookingsTelemetry.Source.StartActivity(
            "outbox.publish", ActivityKind.Producer, TraceHeaders.Read(headers));
        TraceHeaders.Write(headers);
        try
        {
            using var timeout = new CancellationTokenSource(PublishTimeout, clock);
            using var limit = CancellationTokenSource.CreateLinkedTokenSource(ct, timeout.Token);
            await publisher.PublishAsync(new BusMessage(message.Id, message.Type, message.Payload, headers), limit.Token);
        }
        catch (Exception ex) when (ex is not OperationCanceledException || !ct.IsCancellationRequested)
        {
            activity?.SetStatus(ActivityStatusCode.Error);
            activity?.AddException(ex);
            logger.LogWarning(ex, "Attempt {Attempt} to publish message {MessageId} failed", message.Attempts, message.Id);
            await RecordFailureAsync(message, ex.GetType().Name, ct);
            return;
        }

        var now = clock.GetUtcNow();
        await db.Outbox.Where(m => m.Id == message.Id)
            .ExecuteUpdateAsync(set => set.SetProperty(m => m.SentAt, now), ct);
        metrics.Handled("sent");
    }

    private async Task RecordFailureAsync(OutboxMessage message, string error, CancellationToken ct)
    {
        var now = clock.GetUtcNow();
        DateTimeOffset? parkedAt = message.Attempts >= MaxAttempts ? now : null;
        await db.Outbox.Where(m => m.Id == message.Id && m.Attempts == message.Attempts)
            .ExecuteUpdateAsync(set => set
                .SetProperty(m => m.NextAttemptAt, now + PauseAfter(message.Attempts))
                .SetProperty(m => m.ParkedAt, parkedAt)
                .SetProperty(m => m.LastError, error), ct);
        metrics.Handled(parkedAt is null ? "retried" : "parked");
        if (parkedAt is not null)
            logger.LogError("Message {MessageId} is parked after {Attempts} attempts", message.Id, message.Attempts);
    }

    private static TimeSpan PauseAfter(int attempts) => TimeSpan.FromSeconds(Math.Min(3600, 5 * Math.Pow(2, attempts)));
}
