using System.Globalization;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Http.HttpResults;
using Microsoft.AspNetCore.Routing;

namespace Bravo.Host.Application;

internal static class ApplicationEndpointRouteBuilderExtensions
{
    public static IEndpointConventionBuilder MapApplicationApi(this IEndpointRouteBuilder endpoints)
    {
        return endpoints.MapGet("/application", GetApplication);
    }

    private static Ok<ApplicationInfo> GetApplication()
    {
        var application = new ApplicationInfo(
            ThisAssembly.NuGetPackageVersion,
            CultureInfo.CurrentCulture.IetfLanguageTag);

        return TypedResults.Ok(application);
    }
}
