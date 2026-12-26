namespace Samples.Tests.Concurrency;

/// <summary>Holds the first arrivals until the given number has arrived, so that they go on at the same moment. Later arrivals pass.</summary>
internal sealed class Rendezvous(int parties)
{
    private readonly TaskCompletionSource _complete = new(TaskCreationOptions.RunContinuationsAsynchronously);
    private int _arrived;

    public Task ArriveAsync(CancellationToken ct)
    {
        if (Interlocked.Increment(ref _arrived) == parties) _complete.SetResult();
        return _complete.Task.WaitAsync(TimeSpan.FromSeconds(20), ct);
    }
}
