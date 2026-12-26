using System.ComponentModel.DataAnnotations;

namespace Samples.Auth.Auth0;

public sealed class Auth0Options
{
    [Required] public required string Domain { get; init; }
    [Required] public required string Audience { get; init; }
}
