using System.Diagnostics.CodeAnalysis;
using System.Globalization;
using Samples.Persistence;

namespace Samples.Api;

public sealed record PageToken(OrderCursor Last)
{
    public static bool TryParse(string? text, IFormatProvider? format, [NotNullWhen(true)] out PageToken? token)
    {
        token = null;
        var parts = text?.Split('_');
        if (parts is not [var ticksText, var idText]
            || !long.TryParse(ticksText, NumberStyles.None, CultureInfo.InvariantCulture, out var ticks)
            || ticks > DateTimeOffset.MaxValue.UtcTicks
            || !Guid.TryParseExact(idText, "N", out var id))
        {
            return false;
        }

        token = new PageToken(new OrderCursor(new DateTimeOffset(ticks, TimeSpan.Zero), id));
        return true;
    }

    public override string ToString() => string.Create(CultureInfo.InvariantCulture, $"{Last.PlacedAt.UtcTicks}_{Last.Id:N}");
}
