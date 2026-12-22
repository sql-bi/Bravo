using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.DependencyInjection;

namespace Bravo.Host.Diagnostics;

internal static class DiagnosticsServiceCollectionExtensions
{
    public static IServiceCollection AddExceptionDetails(this IServiceCollection services)
    {
        services.Configure<ProblemDetailsOptions>(options =>
        {
            options.CustomizeProblemDetails = AddException;
        });

        return services;
    }

    /// <summary>
    /// Adds the exception behind a problem, with its stack trace, so that the web UI can show it in its diagnostics:
    /// an unhandled exception behind a 500, or a feature's exception behind an expected error. Microsoft advises
    /// against this for an app on the internet, but only a caller with the API key gets it: Bravo's own page, which
    /// runs on the same computer.
    /// </summary>
    private static void AddException(ProblemDetailsContext context)
    {
        if (context.Exception is not { } exception || context.HttpContext.User.Identity?.IsAuthenticated != true)
        {
            return;
        }

        context.ProblemDetails.Extensions["exception"] = new ExceptionDetails(
            exception.GetType().ToString(),
            exception.Message,
            exception.ToString());
    }
}
