namespace Samples.MoneyAndTime;

public static class MoneyAllocator
{
    public static IReadOnlyList<long> Allocate(long amountMinor, int parts) =>
        Allocate(amountMinor, [.. Enumerable.Repeat(1L, parts)]);

    /// <summary>What the division leaves over goes to the first parts, one unit each. A part of weight zero gets nothing.</summary>
    public static IReadOnlyList<long> Allocate(long amountMinor, IReadOnlyList<long> weights)
    {
        var total = weights.Aggregate((Int128)0, (sum, weight) => sum + weight);
        if (total == 0 || weights.Any(weight => weight < 0))
            throw new ArgumentException("The weights are not negative, and one is above zero.", nameof(weights));

        var shares = weights.Select(weight => (long)((Int128)amountMinor * weight / total)).ToArray();
        var left = amountMinor - shares.Sum();
        for (var part = 0; left != 0; part++)
        {
            if (weights[part] == 0) continue;
            shares[part] += Math.Sign(left);
            left -= Math.Sign(left);
        }
        return shares;
    }
}
