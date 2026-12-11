using System;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;
using Microsoft.Extensions.DependencyInjection;

namespace Bravo.Host.ErrorHandling;

internal static class ErrorHandlingExtensions
{
    public static IServiceCollection AddErrorHandling(this IServiceCollection services)
    {
        services.AddProblemDetails(options => options.CustomizeProblemDetails = AddException);

        // By default ASP.NET Core throws for a request it can't bind only in Development, and elsewhere returns an
        // empty 400. Throwing everywhere lets the exception handler put the reason in the problem details.
        services.Configure<RouteHandlerOptions>(options => options.ThrowOnBadRequest = true);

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
    /// Keeps the status code of a request that ASP.NET Core can't bind, such as 400 for malformed JSON, so the page
    /// doesn't take its own mistake for a server bug. ASP.NET Core 10 reports every exception as a 500; version 11
    /// keeps this status code without a selector.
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
    /// Adds what the default problem details leave out: the exception message in <c>detail</c> and its full text in
    /// <c>exception</c>, for the error and diagnostics panes of the page. Only callers with the API token get them,
    /// because the text contains local paths that other users on the machine shouldn't see.
    /// </summary>
    private static void AddException(ProblemDetailsContext context)
    {
        if (context.Exception is null || context.HttpContext.User.Identity?.IsAuthenticated != true)
        {
            return;
        }

        context.ProblemDetails.Detail = context.Exception.Message;
        context.ProblemDetails.Extensions["exception"] = context.Exception.ToString();
    }
}
