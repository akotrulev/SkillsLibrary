using Microsoft.AspNetCore.Http;

namespace Samples.Tenancy;

public sealed class CallerMiddleware(RequestDelegate next)
{
    public Task InvokeAsync(HttpContext http, CallerScope scope)
    {
        if (http.User.HasClaim(claim => claim.Type == TenantIdentity.Claim)) scope.Set(http.User.Caller());
        return next(http);
    }
}
