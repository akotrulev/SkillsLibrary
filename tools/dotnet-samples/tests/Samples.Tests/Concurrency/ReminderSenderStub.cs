using System.Collections.Concurrent;
using Samples.Concurrency;

namespace Samples.Tests.Concurrency;

/// <summary>Holds every reminder until <see cref="Release"/>, and records how many were on their way at once.</summary>
internal sealed class ReminderSenderStub(int expectedAtOnce, Guid? failing = null) : IReminderSender
{
    private readonly TaskCompletionSource _reached = new(TaskCreationOptions.RunContinuationsAsynchronously);
    private readonly TaskCompletionSource _released = new(TaskCreationOptions.RunContinuationsAsynchronously);
    private int _running;

    public ConcurrentQueue<int> RunningAtOnce { get; } = [];

    public ConcurrentQueue<Guid> Sent { get; } = [];

    public Task WaitUntilReachedAsync() => _reached.Task.WaitAsync(TimeSpan.FromSeconds(20));

    public void Release() => _released.TrySetResult();

    public async Task SendAsync(Guid bookingId, CancellationToken ct)
    {
        var running = Interlocked.Increment(ref _running);
        RunningAtOnce.Enqueue(running);
        if (running == expectedAtOnce) _reached.TrySetResult();
        await _released.Task.WaitAsync(ct);
        Interlocked.Decrement(ref _running);
        if (bookingId == failing) throw new InvalidOperationException("The mail server refused it.");
        Sent.Enqueue(bookingId);
    }
}
