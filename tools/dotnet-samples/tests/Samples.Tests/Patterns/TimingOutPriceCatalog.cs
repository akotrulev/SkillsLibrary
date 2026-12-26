using Samples.Patterns;

namespace Samples.Tests.Patterns;

public sealed class TimingOutPriceCatalog(TimingOutPriceCatalog.Script script) : IPriceCatalog
{
    public Task<long?> FindPriceMinorAsync(Guid productId, CancellationToken ct)
    {
        script.Reads++;
        return script.Reads <= script.TimeoutsBeforeSuccess
            ? Task.FromException<long?>(new TimeoutException())
            : Task.FromResult<long?>(1050);
    }

    public Task ChangePriceAsync(Guid productId, long priceMinor, CancellationToken ct)
    {
        script.Writes++;
        return Task.FromException(new TimeoutException());
    }

    public sealed class Script
    {
        public int TimeoutsBeforeSuccess { get; init; }
        public int Reads { get; set; }
        public int Writes { get; set; }
    }
}
