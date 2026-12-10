using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.DependencyInjection;

namespace Bravo.Host.ErrorHandling;

internal static class ErrorHandlingExtensions
{
    public static IServiceCollection AddErrorHandling(this IServiceCollection services)
    {
        services.AddProblemDetails(options =>
        {
            options.CustomizeProblemDetails = AddException;
        });

        return services;
    }

    public static IApplicationBuilder UseErrorHandling(this IApplicationBuilder app)
    {
        app.UseExceptionHandler(new ExceptionHandlerOptions
        {
            StatusCodeSelector = GetStatusCode,
        });
        app.UseStatusCodePages();

        return app;
    }

    /// <summary>
    /// Selects the status code for an unhandled exception. A malformed request keeps its own status code, usually
    /// 400. Without this, ASP.NET Core 10 reports it as a 500 in the Development environment.
    /// </summary>
    private static int GetStatusCode(Exception exception)
    {
        if (exception is BadHttpRequestException badRequest)
        {
            return badRequest.StatusCode;
        }

        return StatusCodes.Status500InternalServerError;
    }

    /// <summary>
    /// Adds the exception message and stack trace to the response. This is safe because the only caller is the web
    /// UI on the same machine, which shows them to the user for troubleshooting.
    /// </summary>
    private static void AddException(ProblemDetailsContext context)
    {
        if (context.Exception is { } exception)
        {
            context.ProblemDetails.Detail = exception.Message;
            context.ProblemDetails.Extensions["exception"] = exception.ToString();
        }
    }
}
