using Bravo.Core.Policies;
using Bravo.Core.Settings;
using Microsoft.Extensions.DependencyInjection;

namespace Bravo.Api.Tests;

internal static class TestHostServiceCollectionExtensions
{
    /// <summary>
    /// Adds the services that the route handlers get from the host, using substitutes for anything outside the
    /// test process. No administrator policy is configured, and the user settings are kept in memory.
    /// </summary>
    public static IServiceCollection AddTestHostServices(this IServiceCollection services)
    {
        services.AddSingleton(TestApi.Environment);
        services.AddSingleton(ApplicationPolicies.None);
        services.AddSingleton<InMemoryUserSettingsStore>();
        services.AddSingleton<IUserSettingsStore>(provider => provider.GetRequiredService<InMemoryUserSettingsStore>());

        return services;
    }
}
