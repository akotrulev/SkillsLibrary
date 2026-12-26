using System.ComponentModel.DataAnnotations;

namespace Samples.Auth.Auth0;

public sealed class Auth0WebOptions
{
    [Required] public required string Domain { get; init; }
    [Required] public required string ClientId { get; init; }
    [Required] public required string ClientSecret { get; init; }
}
