using System.Diagnostics.Metrics;

namespace Samples.Concurrency;

public sealed class OutboxMetrics
{
    private readonly Counter<long> _messages;

    public OutboxMetrics(IMeterFactory meters) =>
        _messages = meters.Create("App.Bookings").CreateCounter<long>("outbox.messages", "{message}", "Outbox messages handled");

    public void Handled(string outcome) =>
        _messages.Add(1, new KeyValuePair<string, object?>("outcome", outcome));
}
