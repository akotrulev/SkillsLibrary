using System.ComponentModel.DataAnnotations;

namespace Samples.Patterns;

public sealed class OrdersOptions
{
    [Required] public required string SupportEmail { get; init; }
    [Range(1, 1000)] public int MaxLines { get; init; } = 100;
}
