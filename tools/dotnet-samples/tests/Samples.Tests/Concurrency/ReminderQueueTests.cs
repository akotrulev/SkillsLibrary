using Samples.Concurrency;

namespace Samples.Tests.Concurrency;

public sealed class ReminderQueueTests
{
    private ReminderQueue _queue = null!;

    [SetUp]
    public async Task FillTheQueue()
    {
        _queue = new ReminderQueue();
        await Task.WhenAll(Enumerable.Range(0, ReminderQueue.Capacity)
            .Select(_ => _queue.EnqueueAsync(Guid.CreateVersion7(), CancellationToken.None).AsTask()));
    }

    [Test]
    public void Should_MakeTheWriterWait_When_TheQueueIsFull()
    {
        var write = _queue.EnqueueAsync(Guid.CreateVersion7(), CancellationToken.None);

        Assert.That((write.IsCompleted, _queue.Waiting), Is.EqualTo((false, 100)));
    }

    [Test]
    public async Task Should_LetTheWriterGoOn_When_OneItemIsRead()
    {
        var write = _queue.EnqueueAsync(Guid.CreateVersion7(), CancellationToken.None).AsTask();

        await _queue.ReadAllAsync(CancellationToken.None).FirstAsync();

        await write.WaitAsync(TimeSpan.FromSeconds(20));
        Assert.That(_queue.Waiting, Is.EqualTo(100));
    }

    [Test]
    public async Task Should_StopWaiting_When_TheWriterGivesUp()
    {
        using var request = new CancellationTokenSource();
        var write = _queue.EnqueueAsync(Guid.CreateVersion7(), request.Token).AsTask();

        await request.CancelAsync();

        await Task.WhenAny(write).WaitAsync(TimeSpan.FromSeconds(20));
        Assert.That(write.IsCanceled, Is.True);
    }
}
