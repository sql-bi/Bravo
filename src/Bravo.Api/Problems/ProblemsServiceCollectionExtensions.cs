using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Http.Json;
using Microsoft.AspNetCore.Routing;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;

namespace Bravo.Api.Problems;

internal static class ProblemsServiceCollectionExtensions
{
    /// <summary>
    /// Adds the services that turn every error response into a problem details response (RFC 9457) with a
    /// <c>code</c> member, regardless of whether the error comes from a route handler, validation, middleware, or
    /// an exception.
    /// </summary>
    public static IServiceCollection AddApiProblems(this IServiceCollection services)
    {
        services.AddProblemDetails();
        services.AddOptions<ProblemDetailsOptions>().Configure<IOptions<JsonOptions>>(Configure);
        services.AddExceptionHandler<BravoExceptionHandler>();
        services.AddExceptionHandler<TelemetryExceptionHandler>();

        // In the Development environment, a route handler throws when it can't bind a parameter, and the
        // exception handler turns that exception into a 500. Set the status instead, as in any other environment.
        // https://learn.microsoft.com/dotnet/api/microsoft.aspnetcore.routing.routehandleroptions.throwonbadrequest
        services.Configure<RouteHandlerOptions>(options => options.ThrowOnBadRequest = false);

        return services;
    }

    private static void Configure(ProblemDetailsOptions options, IOptions<JsonOptions> json)
    {
        var namingPolicy = json.Value.SerializerOptions.PropertyNamingPolicy;
        options.CustomizeProblemDetails = context =>
        {
            if (context.ProblemDetails is HttpValidationProblemDetails validation)
            {
                ValidationErrorNames.UseJsonNames(validation, namingPolicy);
            }

            ProblemCodes.Apply(context);
        };
    }
}
