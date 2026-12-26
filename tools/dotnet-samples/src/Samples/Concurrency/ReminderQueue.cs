using System.Threading.Channels;

namespace Samples.Concurrency;

public sealed class ReminderQueue
{
    public const int Capacity = 100;

    private readonly Channel<Guid> _bookings = Channel.CreateBounded<Guid>(
        new BoundedChannelOptions(Capacity) { FullMode = BoundedChannelFullMode.Wait, SingleReader = true });

    public int Waiting => _bookings.Reader.Count;

    public ValueTask EnqueueAsync(Guid bookingId, CancellationToken ct) => _bookings.Writer.WriteAsync(bookingId, ct);

    public IAsyncEnumerable<Guid> ReadAllAsync(CancellationToken ct) => _bookings.Reader.ReadAllAsync(ct);

    public void Complete() => _bookings.Writer.TryComplete();
}
