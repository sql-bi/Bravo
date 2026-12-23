using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.DependencyInjection;

namespace Bravo.Host.Diagnostics;

internal static class DiagnosticsServiceCollectionExtensions
{
    public static IServiceCollection AddExceptionDetails(this IServiceCollection services)
    {
        services.Configure<ProblemDetailsOptions>(options =>
        {
            options.CustomizeProblemDetails = AddUnhandledException;
        });

        return services;
    }

    /// <summary>
    /// Adds the unhandled exception behind a problem, with its stack trace, so that the web UI can show it in its
    /// diagnostics. Microsoft advises against this for an app on the internet, but only a caller with the API key gets
    /// it: Bravo's own page, which runs on the same computer.
    /// </summary>
    private static void AddUnhandledException(ProblemDetailsContext context)
    {
        var hasApiKey = context.HttpContext.User.Identity?.IsAuthenticated is true;
        if (context.Exception is not null && hasApiKey)
        {
            context.ProblemDetails.AddException(context.Exception);
        }
    }
}
