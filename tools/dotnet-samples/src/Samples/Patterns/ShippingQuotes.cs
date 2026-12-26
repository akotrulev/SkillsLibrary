namespace Samples.Patterns;

public sealed class ShippingQuotes(IEnumerable<IShippingStrategy> strategies)
{
    private readonly Dictionary<ShippingMethod, IShippingStrategy> _byMethod = strategies.ToDictionary(s => s.Method);

    public long FeeMinor(ShippingMethod method, Parcel parcel) =>
        _byMethod.TryGetValue(method, out var strategy)
            ? strategy.FeeMinor(parcel)
            : throw new ArgumentOutOfRangeException(nameof(method), method, "No strategy is registered for this method.");
}
