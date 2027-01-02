using Bravo.Host.Authentication;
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
    /// Adds an unhandled exception to the problem details, for the web UI's diagnostics. Microsoft advises against
    /// returning exceptions from an app on the internet, but here only a caller with the API key gets them.
    /// </summary>
    private static void AddUnhandledException(ProblemDetailsContext context)
    {
        var hasApiKey = context.HttpContext.User.Identity?.AuthenticationType == ApiKeyAuthenticationHandler.SchemeName;
        if (context.Exception is not null && hasApiKey)
        {
            context.ProblemDetails.AddException(context.Exception);
        }
    }
}
