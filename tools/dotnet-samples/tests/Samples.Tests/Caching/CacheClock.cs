using Microsoft.Extensions.Internal;

namespace Samples.Tests.Caching;

public sealed class CacheClock(TimeProvider time) : ISystemClock
{
    public DateTimeOffset UtcNow => time.GetUtcNow();
}
