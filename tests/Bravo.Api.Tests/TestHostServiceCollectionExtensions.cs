using Bravo.Core.Network;
using Bravo.Core.Policies;
using Bravo.Core.Settings;
using Microsoft.Extensions.DependencyInjection;
using NSubstitute;

namespace Bravo.Api.Tests;

internal static class TestHostServiceCollectionExtensions
{
    /// <summary>
    /// Adds the services that the route handlers get from the host, using substitutes for anything outside the
    /// test process. No administrator policy is configured, the user settings are kept in memory, and the proxy
    /// credential prompt and store are substitutes.
    /// </summary>
    public static IServiceCollection AddTestHostServices(this IServiceCollection services)
    {
        services.AddSingleton(TestApi.Environment);
        services.AddSingleton(ApplicationPolicies.None);
        services.AddSingleton<InMemoryUserSettingsStore>();
        services.AddSingleton<IUserSettingsStore>(provider => provider.GetRequiredService<InMemoryUserSettingsStore>());
        services.AddSingleton(Substitute.For<IProxyCredentialPrompt>());
        services.AddSingleton(Substitute.For<IProxyCredentialStore>());
        services.AddTransient<ProxyCredentialProvider>();

        return services;
    }
}
