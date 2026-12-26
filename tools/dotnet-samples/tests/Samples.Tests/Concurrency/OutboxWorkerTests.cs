using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Time.Testing;
using Samples.Concurrency;

namespace Samples.Tests.Concurrency;

public sealed class OutboxWorkerTests
{
    [Test]
    public async Task Should_RunAgainAfterTheInterval_When_ARunFailed()
    {
        var clock = new FakeTimeProvider();
        var runs = new FailingScopes();
        using var worker = new OutboxWorker(runs, clock, NullLogger<OutboxWorker>.Instance);
        await worker.StartAsync(CancellationToken.None);
        await runs.WaitForFirstAsync();

        clock.Advance(TimeSpan.FromSeconds(1));

        await runs.WaitForSecondAsync();
        await worker.StopAsync(CancellationToken.None);
        Assert.That(worker.ExecuteTask!.IsCanceled, Is.True);
    }

    private sealed class FailingScopes : IServiceScopeFactory
    {
        private readonly TaskCompletionSource _first = new(TaskCreationOptions.RunContinuationsAsynchronously);
        private readonly TaskCompletionSource _second = new(TaskCreationOptions.RunContinuationsAsynchronously);

        public Task WaitForFirstAsync() => _first.Task.WaitAsync(TimeSpan.FromSeconds(20));

        public Task WaitForSecondAsync() => _second.Task.WaitAsync(TimeSpan.FromSeconds(20));

        public IServiceScope CreateScope()
        {
            if (!_first.TrySetResult()) _second.TrySetResult();
            throw new InvalidOperationException("The database is down.");
        }
    }
}
