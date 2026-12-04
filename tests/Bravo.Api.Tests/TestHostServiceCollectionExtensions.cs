using Microsoft.Extensions.DependencyInjection;

namespace Bravo.Api.Tests;

internal static class TestHostServiceCollectionExtensions
{
    /// <summary>
    /// Adds the services that the route handlers get from the host, using substitutes for anything outside the
    /// test process.
    /// </summary>
    public static IServiceCollection AddTestHostServices(this IServiceCollection services)
    {
        services.AddSingleton(TestApi.Environment);

        return services;
    }
}
