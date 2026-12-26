using System.Diagnostics.CodeAnalysis;

namespace Samples.MoneyAndTime;

public sealed record Currency
{
    private static readonly Currency[] Supported =
    [
        new("EUR", 0.01m),
        new("USD", 0.01m),
        new("JPY", 1m),
        new("KWD", 0.001m),
    ];

    private Currency(string code, decimal unit) => (Code, Unit) = (code, unit);

    public string Code { get; }

    /// <summary>The smallest amount of this currency, from the "minor unit" column of ISO 4217.</summary>
    public decimal Unit { get; }

    public static Currency Of(string code) =>
        TryOf(code, out var currency) ? currency : throw new ArgumentException($"The currency {code} is not supported.", nameof(code));

    public static bool TryOf(string? code, [NotNullWhen(true)] out Currency? currency) =>
        (currency = Array.Find(Supported, supported => supported.Code == code)) is not null;
}
