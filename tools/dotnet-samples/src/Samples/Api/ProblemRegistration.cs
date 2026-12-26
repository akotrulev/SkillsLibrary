using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Extensions.DependencyInjection;

namespace Samples.Api;

public static class ProblemRegistration
{
    public static IServiceCollection AddProblems(this IServiceCollection services)
    {
        services.AddExceptionHandler<UnexpectedErrorHandler>();
        return services.AddProblemDetails(options => options.CustomizeProblemDetails = context =>
            context.ProblemDetails.Extensions.TryAdd("code", CodeOf(context.ProblemDetails)));
    }

    private static string CodeOf(ProblemDetails problem) => problem.Status switch
    {
        _ when problem is HttpValidationProblemDetails => "validation-failed",
        StatusCodes.Status400BadRequest => "malformed-request",
        StatusCodes.Status401Unauthorized => "not-signed-in",
        StatusCodes.Status403Forbidden => "not-allowed",
        StatusCodes.Status404NotFound => "not-found",
        StatusCodes.Status413PayloadTooLarge => "too-large",
        StatusCodes.Status429TooManyRequests => "too-many-requests",
        StatusCodes.Status504GatewayTimeout => "timed-out",
        >= 500 => "internal-error",
        _ => "request-refused",
    };
}
