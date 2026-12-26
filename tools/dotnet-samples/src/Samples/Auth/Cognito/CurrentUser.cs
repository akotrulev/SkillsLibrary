using System.Security.Claims;

namespace Samples.Auth.Cognito;

public sealed record CurrentUser(string? Subject, IReadOnlyList<string> Groups, IReadOnlyList<string> Scopes)
{
    public static CurrentUser From(ClaimsPrincipal user) => new(
        user.FindFirstValue("sub"),
        [.. user.FindAll("cognito:groups").Select(claim => claim.Value)],
        user.FindFirstValue("scope")?.Split(' ') ?? []);
}
