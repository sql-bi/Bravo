using System.Globalization;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Routing;
using Microsoft.Extensions.Hosting;

namespace Bravo.Host.Hosting;

internal static class ApplicationApi
{
    public static IEndpointRouteBuilder MapApplicationApi(this IEndpointRouteBuilder endpoints)
    {
        endpoints.MapGet("/application", GetApplication);
        return endpoints;
    }

    private static ApplicationInfo GetApplication(IHostEnvironment environment)
    {
        return new ApplicationInfo(
            Version: ThisAssembly.NuGetPackageVersion,
            Culture: CultureInfo.CurrentCulture.IetfLanguageTag,
            Debug: environment.IsDevelopment());
    }
}
