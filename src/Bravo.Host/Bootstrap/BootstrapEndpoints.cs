using System.Globalization;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Routing;
using Microsoft.Extensions.Hosting;

namespace Bravo.Host.Bootstrap;

internal static class BootstrapEndpoints
{
    public static IEndpointRouteBuilder MapBootstrap(this IEndpointRouteBuilder endpoints)
    {
        endpoints.MapGet("/bootstrap", GetBootstrap);
        return endpoints;
    }

    private static BootstrapResponse GetBootstrap(IHostEnvironment environment) => new(
        Version: ThisAssembly.NuGetPackageVersion,
        Culture: new BootstrapCulture(CultureInfo.CurrentCulture.IetfLanguageTag),
        Debug: environment.IsDevelopment());
}
