using Microsoft.AspNetCore.Http;
using Microsoft.Net.Http.Headers;

namespace Samples.Caching;

public static class ConditionalResults
{
    public static IResult OkUnlessKnown<T>(this HttpContext http, uint version, T body)
    {
        var tag = new EntityTagHeaderValue($"\"{version}\"");
        var response = http.Response.GetTypedHeaders();
        response.ETag = tag;
        response.CacheControl = new CacheControlHeaderValue { Private = true, NoCache = true };

        var known = http.Request.GetTypedHeaders().IfNoneMatch;
        return known.Any(sent => sent.Compare(tag, useStrongComparison: false))
            ? TypedResults.StatusCode(StatusCodes.Status304NotModified)
            : TypedResults.Ok(body);
    }
}
