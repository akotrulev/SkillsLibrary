using Microsoft.Extensions.Caching.Hybrid;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Testing;
using Microsoft.Extensions.Time.Testing;

namespace Samples.Tests.Caching;

public sealed class ReplicaTests
{
    private static readonly Guid Tenant = Guid.CreateVersion7();
    private static readonly HybridCacheEntryOptions Lifetime = new()
    {
        Expiration = TimeSpan.FromMinutes(5),
        LocalCacheExpiration = TimeSpan.FromSeconds(30),
    };

    private FakeTimeProvider _time = null!;
    private PriceListSourceStub _source = null!;
    private Replica _writer = null!;
    private Replica _other = null!;

    [SetUp]
    public void SetUp()
    {
        _time = new FakeTimeProvider(new DateTimeOffset(2026, 12, 1, 12, 0, 0, TimeSpan.Zero));
        _source = new PriceListSourceStub();
        _source.SetPrice(Tenant, 100);
        var shared = new SharedStore(new CacheClock(_time));
        _writer = new Replica(_source, _time, shared);
        _other = new Replica(_source, _time, shared);
    }

    [TearDown]
    public void TearDown()
    {
        _writer.Dispose();
        _other.Dispose();
        _source.Dispose();
    }

    [Test]
    public async Task Should_ReuseTheSharedEntry_When_AnotherReplicaFilledIt()
    {
        await _writer.PriceAsync(Tenant);
        await _other.PriceAsync(Tenant);

        Assert.That(_source.Loads, Is.EqualTo(1));
    }

    [Test]
    public async Task Should_LoadOncePerReplica_When_BothMissTogether()
    {
        _source.Hold();
        var reads = new[] { _writer.PriceAsync(Tenant), _writer.PriceAsync(Tenant), _other.PriceAsync(Tenant) };
        _source.Answer();
        await Task.WhenAll(reads);

        Assert.That(_source.Loads, Is.EqualTo(2));
    }

    [TestCase(29, 100)]
    [TestCase(30, 200)]
    public async Task Should_ShowTheChangeOnAnotherReplica_When_ItsLocalCopyExpires(int seconds, long expected)
    {
        await _writer.PriceAsync(Tenant);
        await _other.PriceAsync(Tenant);
        _source.SetPrice(Tenant, 200);
        await _writer.Prices.ForgetAsync(Tenant);

        _time.Advance(TimeSpan.FromSeconds(seconds));

        Assert.That(await _other.PriceAsync(Tenant), Is.EqualTo(expected));
    }

    [TestCase(299, "old")]
    [TestCase(300, "new")]
    public async Task Should_KeepATaggedValueOnAnotherReplica_When_TheTagIsRemovedElsewhere(int seconds, string expected)
    {
        await ReadTaggedAsync(_writer, "old");
        await ReadTaggedAsync(_other, "old");
        _time.Advance(TimeSpan.FromSeconds(1));
        await _writer.Cache.RemoveByTagAsync("tenant-1");

        _time.Advance(TimeSpan.FromSeconds(seconds - 1));

        Assert.That(await ReadTaggedAsync(_other, "new"), Is.EqualTo(expected));
    }

    [Test]
    public async Task Should_KeepAnsweringNull_When_TheValueWasMissingAtFirst()
    {
        await ReadOptionalAsync(null);

        Assert.That(await ReadOptionalAsync("created"), Is.Null);
    }

    [Test]
    public async Task Should_StillAnswer_When_RedisIsDown()
    {
        using var alone = new Replica(_source, _time, redis: "127.0.0.1:1");

        Assert.That(await alone.PriceAsync(Tenant), Is.EqualTo(100));
    }

    [Test]
    public async Task Should_LogAndContinue_When_RedisIsDownDuringAnInvalidation()
    {
        using var alone = new Replica(_source, _time, redis: "127.0.0.1:1");

        await alone.Prices.ForgetAsync(Tenant);

        var warning = alone.Services.GetFakeLogCollector().GetSnapshot()
            .Single(line => line.Category == "Samples.Caching.CachedPriceList");
        Assert.That(warning.Level, Is.EqualTo(LogLevel.Warning));
        Assert.That(warning.Message, Does.Contain(Tenant.ToString()));
    }

    private async Task<string?> ReadOptionalAsync(string? current) =>
        await _writer.Cache.GetOrCreateAsync(
            "v1:optional", _ => ValueTask.FromResult(current), Lifetime, cancellationToken: CancellationToken.None);

    private static async Task<string> ReadTaggedAsync(Replica replica, string current) =>
        await replica.Cache.GetOrCreateAsync(
            "v1:report", _ => ValueTask.FromResult(current), Lifetime, ["tenant-1"], CancellationToken.None);
}
