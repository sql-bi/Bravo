using Bravo.Core.Browser;
using Bravo.Core.Files;
using Bravo.Core.Network;
using Bravo.Core.Policies;
using Bravo.Core.Settings;
using Bravo.Core.Telemetry;
using Microsoft.Extensions.DependencyInjection;
using NSubstitute;

namespace Bravo.Api.Tests;

internal static class TestHostServiceCollectionExtensions
{
    /// <summary>
    /// Adds the services that the route handlers get from the host, using substitutes for anything outside the
    /// test process. No administrator policy is configured, the user settings are kept in memory, and the proxy
    /// credential prompt and store are substitutes. The telemetry client is a substitute too, and no telemetry
    /// connection string is configured. The browser launcher and the file picker are substitutes, so no test
    /// opens a browser or shows a dialog.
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
        services.AddSingleton(Substitute.For<ITelemetryClient>());
        services.AddSingleton(TestApi.TelemetryProperties);
        services.AddSingleton(Substitute.For<IBrowserLauncher>());
        services.AddSingleton(Substitute.For<IFilePicker>());

        return services;
    }
}
