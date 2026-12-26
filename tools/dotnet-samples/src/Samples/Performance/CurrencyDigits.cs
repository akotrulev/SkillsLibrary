using System.Collections.Frozen;

namespace Samples.Performance;

public sealed class CurrencyDigits(IEnumerable<KeyValuePair<string, int>> digits)
{
    private readonly FrozenDictionary<string, int> _digits = digits.ToFrozenDictionary(StringComparer.Ordinal);

    public int? Of(string currency) => _digits.TryGetValue(currency, out var digits) ? digits : null;
}
