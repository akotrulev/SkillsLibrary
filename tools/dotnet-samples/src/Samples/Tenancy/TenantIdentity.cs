using System.Security.Claims;

namespace Samples.Tenancy;

public static class TenantIdentity
{
    public const string Claim = "https://yourco.com/tenant_id";

    public static Caller Caller(this ClaimsPrincipal user) => new(
        Guid.Parse(Required(user, Claim)),
        Required(user, "sub"));

    private static string Required(ClaimsPrincipal user, string claim) =>
        user.FindFirstValue(claim) ?? throw new InvalidOperationException($"The token has no claim {claim}.");
}
