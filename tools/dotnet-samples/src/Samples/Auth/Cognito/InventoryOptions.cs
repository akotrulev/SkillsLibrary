using System.ComponentModel.DataAnnotations;

namespace Samples.Auth.Cognito;

public sealed class InventoryOptions
{
    [Required] public required Uri BaseUrl { get; init; }
    [Required] public required Uri TokenUrl { get; init; }
    [Required] public required string Scope { get; init; }
    [Required] public required string ClientId { get; init; }
    [Required] public required string ClientSecret { get; init; }
}
