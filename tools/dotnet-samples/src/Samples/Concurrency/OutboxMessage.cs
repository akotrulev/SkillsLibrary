using System.Text.Json;
using Samples.Telemetry;

namespace Samples.Concurrency;

public sealed class OutboxMessage
{
    private OutboxMessage() { }

    public required Guid Id { get; init; }
    public required string Type { get; init; }
    public required string Payload { get; init; }
    public required string Headers { get; init; }
    public required DateTimeOffset OccurredAt { get; init; }
    public required DateTimeOffset NextAttemptAt { get; init; }
    public int Attempts { get; private set; }
    public string? LastError { get; private set; }
    public DateTimeOffset? SentAt { get; private set; }
    public DateTimeOffset? ParkedAt { get; private set; }

    public static OutboxMessage Of<TEvent>(string type, TEvent payload, DateTimeOffset now)
    {
        var headers = new Dictionary<string, string>();
        TraceHeaders.Write(headers);
        return new OutboxMessage
        {
            Id = Guid.CreateVersion7(now),
            Type = type,
            Payload = JsonSerializer.Serialize(payload, JsonSerializerOptions.Web),
            Headers = JsonSerializer.Serialize(headers),
            OccurredAt = now,
            NextAttemptAt = now,
        };
    }
}
