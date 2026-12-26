using System.Security.Claims;

namespace Samples.Auth.Auth0;

public sealed record CurrentUser(string? Subject, string? TenantId, IReadOnlyList<string> Permissions)
{
    public static CurrentUser From(ClaimsPrincipal user) => new(
        user.FindFirstValue("sub"),
        user.FindFirstValue("https://yourco.com/tenant_id"),
        [.. user.FindAll("permissions").Select(claim => claim.Value)]);
}
