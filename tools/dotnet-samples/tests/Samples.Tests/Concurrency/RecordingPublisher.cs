using System.Collections.Concurrent;
using Samples.Concurrency;

namespace Samples.Tests.Concurrency;

internal sealed class RecordingPublisher(Func<BusMessage, CancellationToken, Task>? broker = null) : IMessagePublisher
{
    public ConcurrentQueue<BusMessage> Received { get; } = [];

    public Task PublishAsync(BusMessage message, CancellationToken ct)
    {
        Received.Enqueue(message);
        return broker?.Invoke(message, ct) ?? Task.CompletedTask;
    }
}
