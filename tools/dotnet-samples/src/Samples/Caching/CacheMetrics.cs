using System.Diagnostics.Metrics;

namespace Samples.Caching;

public sealed class CacheMetrics
{
    private readonly Counter<long> _reads;
    private readonly Counter<long> _fills;

    public CacheMetrics(IMeterFactory meters)
    {
        var meter = meters.Create("App.Cache");
        _reads = meter.CreateCounter<long>("cache.reads", "{read}", "Reads of a cached value");
        _fills = meter.CreateCounter<long>("cache.fills", "{fill}", "Reads that went to the source");
    }

    public void Read(string cache) => _reads.Add(1, new KeyValuePair<string, object?>("cache", cache));

    public void Filled(string cache) => _fills.Add(1, new KeyValuePair<string, object?>("cache", cache));
}
