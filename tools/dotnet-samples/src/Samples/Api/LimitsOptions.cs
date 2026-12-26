using System.ComponentModel.DataAnnotations;

namespace Samples.Api;

public sealed class LimitsOptions
{
    [Range(1, 100_000)] public int RequestsPerMinute { get; init; } = 300;
    [Range(1_024, 10_485_760)] public long MaxBodyBytes { get; init; } = 1_048_576;
    [Range(1, 60)] public int RequestSeconds { get; init; } = 10;
    public IReadOnlyList<string> AllowedOrigins { get; init; } = [];
}
