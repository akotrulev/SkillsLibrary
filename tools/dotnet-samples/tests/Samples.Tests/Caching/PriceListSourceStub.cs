using System.Collections.Concurrent;
using Samples.Caching;

namespace Samples.Tests.Caching;

public sealed class PriceListSourceStub : IPriceListSource, IDisposable
{
    private readonly ConcurrentDictionary<Guid, long> _prices = new();
    private readonly SemaphoreSlim _started = new(0);
    private TaskCompletionSource _answer = Answered();
    private int _loads;

    public int Loads => _loads;
    public Exception? Failure { get; set; }

    public void SetPrice(Guid tenantId, long amountMinor) => _prices[tenantId] = amountMinor;

    public void Hold() => _answer = NewSignal();

    public void Answer() => _answer.SetResult();

    public Task WaitForALoadAsync() => _started.WaitAsync();

    public async Task<PriceList> LoadAsync(Guid tenantId, CancellationToken ct)
    {
        Interlocked.Increment(ref _loads);
        var amount = _prices.GetValueOrDefault(tenantId);
        _started.Release();
        await _answer.Task.WaitAsync(ct);
        return Failure is null ? new PriceList([new PriceItem("SKU-1", "EUR", amount)]) : throw Failure;
    }

    public void Dispose() => _started.Dispose();

    private static TaskCompletionSource NewSignal() => new(TaskCreationOptions.RunContinuationsAsynchronously);

    private static TaskCompletionSource Answered()
    {
        var signal = NewSignal();
        signal.SetResult();
        return signal;
    }
}
