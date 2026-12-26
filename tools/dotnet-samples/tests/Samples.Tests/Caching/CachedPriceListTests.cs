using System.Diagnostics.Metrics;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Diagnostics.Metrics.Testing;
using Microsoft.Extensions.Time.Testing;

namespace Samples.Tests.Caching;

public sealed class CachedPriceListTests
{
    private static readonly Guid TenantA = Guid.CreateVersion7();
    private static readonly Guid TenantB = Guid.CreateVersion7();

    private FakeTimeProvider _time = null!;
    private PriceListSourceStub _source = null!;
    private Replica _replica = null!;

    [SetUp]
    public void SetUp()
    {
        _time = new FakeTimeProvider(new DateTimeOffset(2026, 12, 1, 12, 0, 0, TimeSpan.Zero));
        _source = new PriceListSourceStub();
        _source.SetPrice(TenantA, 100);
        _source.SetPrice(TenantB, 900);
        _replica = new Replica(_source, _time);
    }

    [TearDown]
    public void TearDown()
    {
        _replica.Dispose();
        _source.Dispose();
    }

    [Test]
    public async Task Should_LoadOnce_When_ManyCallersArriveTogether()
    {
        _source.Hold();
        var reads = Enumerable.Range(0, 50).Select(_ => _replica.PriceAsync(TenantA)).ToArray();
        _source.Answer();

        var prices = await Task.WhenAll(reads);

        Assert.That(prices, Is.All.EqualTo(100));
        Assert.That(_source.Loads, Is.EqualTo(1));
    }

    [Test]
    public async Task Should_KeepTenantsApart_When_BothReadTheSameList()
    {
        var first = await _replica.PriceAsync(TenantA);
        var second = await _replica.PriceAsync(TenantB);

        Assert.That((first, second), Is.EqualTo((100L, 900L)));
    }

    [Test]
    public async Task Should_KeepTheOtherTenantsEntry_When_OneIsForgotten()
    {
        await _replica.PriceAsync(TenantA);
        await _replica.PriceAsync(TenantB);

        await _replica.Prices.ForgetAsync(TenantA);
        await _replica.PriceAsync(TenantB);

        Assert.That(_source.Loads, Is.EqualTo(2));
    }

    [Test]
    public async Task Should_ReadAgain_When_TheLocalLifetimeEnds()
    {
        await _replica.PriceAsync(TenantA);
        _source.SetPrice(TenantA, 200);
        _time.Advance(TimeSpan.FromSeconds(30));

        Assert.That(await _replica.PriceAsync(TenantA), Is.EqualTo(200));
    }

    [Test]
    public async Task Should_ReadAgain_When_TheFirstLoadFailed()
    {
        _source.Failure = new TimeoutException();
        await Assert.ThrowsAsync<TimeoutException>(() => _replica.PriceAsync(TenantA));
        _source.Failure = null;

        Assert.That(await _replica.PriceAsync(TenantA), Is.EqualTo(100));
    }

    [Test]
    public async Task Should_FinishTheLoad_When_TheFirstCallerLeavesAndAnotherWaits()
    {
        _source.Hold();
        using var leaving = new CancellationTokenSource();
        var first = _replica.Prices.GetAsync(TenantA, leaving.Token);
        var second = _replica.PriceAsync(TenantA);
        await _source.WaitForALoadAsync();

        await leaving.CancelAsync();
        await Task.WhenAny(first);
        _source.Answer();

        Assert.That(first.IsCanceled, Is.True);
        Assert.That(await second, Is.EqualTo(100));
        Assert.That(_source.Loads, Is.EqualTo(1));
    }

    [Test]
    public async Task Should_KeepTheOldValue_When_ALoadStartedBeforeTheChange()
    {
        _source.Hold();
        var early = _replica.PriceAsync(TenantA);
        await _source.WaitForALoadAsync();
        _source.SetPrice(TenantA, 200);
        await _replica.Prices.ForgetAsync(TenantA);
        _source.Answer();
        await early;

        Assert.That(await _replica.PriceAsync(TenantA), Is.EqualTo(100));
    }

    [Test]
    public async Task Should_CountReadsAndFills_When_AValueIsReadTwice()
    {
        var meters = _replica.Services.GetRequiredService<IMeterFactory>();
        using var reads = new MetricCollector<long>(meters, "App.Cache", "cache.reads");
        using var fills = new MetricCollector<long>(meters, "App.Cache", "cache.fills");

        await _replica.PriceAsync(TenantA);
        await _replica.PriceAsync(TenantA);

        Assert.That((reads.GetMeasurementSnapshot().Count, fills.GetMeasurementSnapshot().Count), Is.EqualTo((2, 1)));
    }
}
