using System.Security.Cryptography;
using System.Text.Json;

namespace Samples.Concurrency;

public sealed class IdempotencyKey
{
    public required Guid CustomerId { get; init; }
    public required string Key { get; init; }
    public required string RequestHash { get; init; }
    public required Guid BookingId { get; init; }
    public required DateTimeOffset CreatedAt { get; init; }

    public static string HashOf(BookSeat command) =>
        Convert.ToHexStringLower(SHA256.HashData(JsonSerializer.SerializeToUtf8Bytes(command)));
}
