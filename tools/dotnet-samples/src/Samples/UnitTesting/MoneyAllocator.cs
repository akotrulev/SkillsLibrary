namespace Samples.UnitTesting;

public static class MoneyAllocator
{
    public static IReadOnlyList<long> Allocate(long amountMinor, int parts)
    {
        var (share, remainder) = Math.DivRem(amountMinor, parts);
        return [.. Enumerable.Range(0, parts).Select(part => part < remainder ? share + 1 : share)];
    }
}
