using Microsoft.Extensions.Caching.Distributed;
using Microsoft.Extensions.Caching.Memory;
using Microsoft.Extensions.Options;

namespace Samples.Tests.Caching;

/// <summary>Stands in for Redis: HybridCache ignores the exact type MemoryDistributedCache.</summary>
public sealed class SharedStore(CacheClock clock)
    : MemoryDistributedCache(Options.Create(new MemoryDistributedCacheOptions { Clock = clock }));
