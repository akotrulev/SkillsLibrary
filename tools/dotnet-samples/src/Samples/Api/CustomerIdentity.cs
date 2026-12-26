using System.Security.Claims;

namespace Samples.Api;

public static class CustomerIdentity
{
    public const string Claim = "https://yourco.com/customer_id";

    public static Guid CustomerId(this ClaimsPrincipal user) =>
        Guid.Parse(user.FindFirstValue(Claim)
            ?? throw new InvalidOperationException("The endpoint's policy does not require the customer claim."));
}
