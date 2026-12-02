using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Http.Json;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;

namespace Bravo.Api.Problems;

internal static class ProblemsServiceCollectionExtensions
{
    /// <summary>
    /// Registers the services that make every error response a problem details response (RFC 9457) with a
    /// <c>code</c> member, whether a route handler, validation, a middleware or an exception produced the error.
    /// </summary>
    /// <remarks>
    /// An exception that is not a <c>BravoException</c> is also sent as telemetry.
    /// </remarks>
    public static IServiceCollection AddApiProblems(this IServiceCollection services)
    {
        services.AddProblemDetails();
        services.AddOptions<ProblemDetailsOptions>().Configure<IOptions<JsonOptions>>(Customize);

        // The exception handler middleware calls the handlers in registration order until one returns true.
        // BravoExceptionHandler comes first, so that UnexpectedExceptionTelemetry receives only the exceptions
        // that are not a BravoException.
        services.AddExceptionHandler<BravoExceptionHandler>();
        services.AddExceptionHandler<UnexpectedExceptionTelemetry>();

        return services;
    }

    private static void Customize(ProblemDetailsOptions options, IOptions<JsonOptions> json)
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
