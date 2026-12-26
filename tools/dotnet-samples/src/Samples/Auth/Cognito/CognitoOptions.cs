using System.ComponentModel.DataAnnotations;

namespace Samples.Auth.Cognito;

public sealed class CognitoOptions
{
    [Required] public required string Region { get; init; }
    [Required] public required string UserPoolId { get; init; }
    public string[] AllowedClientIds { get; init; } = [];

    public string Issuer => $"https://cognito-idp.{Region}.amazonaws.com/{UserPoolId}";
}
