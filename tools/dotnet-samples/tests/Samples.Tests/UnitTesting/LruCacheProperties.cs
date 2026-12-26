using CsCheck;
using Samples.UnitTesting;

namespace Samples.Tests.UnitTesting;

public sealed class LruCacheProperties
{
    [Test]
    public void Should_BehaveLikeADictionary_When_AnyOperationSequenceRuns()
    {
        Gen.Const(() => (new LruCache<int, int>(capacity: 1_000), new Dictionary<int, int>()))
            .SampleModelBased(
                Gen.Select(Gen.Int[0, 50], Gen.Int).Operation<LruCache<int, int>, Dictionary<int, int>>(
                    (cache, kv) => cache.Set(kv.Item1, kv.Item2),
                    (model, kv) => model[kv.Item1] = kv.Item2),
                Gen.Int[0, 50].Operation<LruCache<int, int>, Dictionary<int, int>>(
                    (cache, key) => cache.Remove(key),
                    (model, key) => model.Remove(key)),
                equal: (cache, model) => cache.Count == model.Count
                    && model.All(kv => cache.TryGet(kv.Key, out var value) && value == kv.Value));
    }

    [Test]
    public void Should_EvictTheOldest_When_TheCacheIsFull()
    {
        var cache = new LruCache<string, int>(capacity: 2);
        cache.Set("first", 1);
        cache.Set("second", 2);
        cache.TryGet("first", out _);

        cache.Set("third", 3);

        Assert.That(cache.TryGet("second", out _), Is.False);
    }
}
