namespace Samples.UnitTesting;

public sealed class Basket
{
    private readonly SortedDictionary<string, int> _quantities = new(StringComparer.Ordinal);

    public IReadOnlyDictionary<string, int> Quantities => _quantities;

    public void Add(string sku) => _quantities[sku] = _quantities.GetValueOrDefault(sku) + 1;
}
