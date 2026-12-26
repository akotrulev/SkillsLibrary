using System.Diagnostics;
using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using Samples.Telemetry;

namespace Samples.Concurrency;

/// <summary>Adds the points of a confirmed booking. Returns false when the message was handled before, and then changes nothing.</summary>
public sealed class BookingPointsConsumer(BookingsDbContext db, TimeProvider clock)
{
    private const string Consumer = "booking-points";
    private const int PointsPerBooking = 10;

    public async Task<bool> HandleAsync(BusMessage message, CancellationToken ct)
    {
        using var activity = BookingsTelemetry.Source.StartActivity(
            "booking-points.handle", ActivityKind.Consumer, TraceHeaders.Read(message.Headers));
        var confirmed = JsonSerializer.Deserialize<BookingConfirmed>(message.Payload, JsonSerializerOptions.Web)
            ?? throw new JsonException("The payload is null.");

        var strategy = db.Database.CreateExecutionStrategy();
        return await strategy.ExecuteAsync(async token =>
        {
            await using var transaction = await db.Database.BeginTransactionAsync(token);
            var isNew = await db.Database.ExecuteSqlAsync($"""
                INSERT INTO inbox (consumer, message_id, received_at)
                VALUES ({Consumer}, {message.Id}, {clock.GetUtcNow()})
                ON CONFLICT DO NOTHING
                """, token);
            if (isNew == 0) return false;

            var changed = await db.PointsAccounts.Where(a => a.CustomerId == confirmed.CustomerId)
                .ExecuteUpdateAsync(set => set.SetProperty(a => a.Points, a => a.Points + PointsPerBooking), token);
            if (changed == 0) throw new InvalidOperationException($"Customer {confirmed.CustomerId} has no points account.");

            await transaction.CommitAsync(token);
            return true;
        }, ct);
    }
}
