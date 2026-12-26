using System.Globalization;

namespace Samples.Performance;

public readonly record struct StatementLine(string Reference, long AmountMinor)
{
    public static StatementLine Parse(ReadOnlySpan<char> line)
    {
        var separator = line.IndexOf(';');
        if (separator < 0) throw new FormatException("A statement line has the form reference;amount");

        var amount = long.Parse(line[(separator + 1)..], NumberStyles.AllowLeadingSign, CultureInfo.InvariantCulture);
        return new StatementLine(line[..separator].ToString(), amount);
    }
}
