using System.ComponentModel.DataAnnotations;

namespace Samples.Auth.Auth0;

public sealed class InventoryOptions
{
    [Required] public required Uri BaseUrl { get; init; }
    [Required] public required string Audience { get; init; }
    [Required] public required string ClientId { get; init; }
    [Required] public required string ClientSecret { get; init; }
}
