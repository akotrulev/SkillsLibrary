using System.Globalization;
using System.Security.Cryptography;
using System.Text;
using Microsoft.Extensions.Options;

namespace Samples.Api;

/// <summary>Checks an HMAC-SHA256 of "timestamp.body", sent as lowercase hex.</summary>
public sealed class WebhookSignature(IOptions<WebhookOptions> options, TimeProvider clock)
{
    private const int WindowSeconds = 300;

    public bool IsValid(string? timestamp, string? signature, ReadOnlySpan<byte> body)
    {
        if (signature is null || !long.TryParse(timestamp, NumberStyles.None, CultureInfo.InvariantCulture, out var sentAt))
            return false;

        var now = clock.GetUtcNow().ToUnixTimeSeconds();
        if (sentAt < now - WindowSeconds || sentAt > now + WindowSeconds) return false;

        using var hmac = IncrementalHash.CreateHMAC(HashAlgorithmName.SHA256, Encoding.UTF8.GetBytes(options.Value.Secret));
        hmac.AppendData(Encoding.UTF8.GetBytes($"{timestamp}."));
        hmac.AppendData(body);
        var expected = Convert.ToHexStringLower(hmac.GetHashAndReset());
        return CryptographicOperations.FixedTimeEquals(Encoding.UTF8.GetBytes(expected), Encoding.UTF8.GetBytes(signature));
    }
}
