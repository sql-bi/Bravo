using System;
using System.Net.Http;
using Bravo.Core.Browser;
using Bravo.Core.Files;
using Bravo.Core.Hosting;
using Bravo.Core.Network;
using Bravo.Core.Policies;
using Bravo.Core.PowerBIDesktop;
using Bravo.Core.PowerBIService;
using Bravo.Core.Settings;
using Bravo.Core.Telemetry;
using Bravo.Core.Tests.Updates;
using Bravo.Core.Updates;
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
    /// opens a browser or shows a dialog. The update check reads <see cref="TestUpdateFeed"/>, and the
    /// installation reader and the system beep are substitutes. The Power BI Desktop report source and launcher are
    /// substitutes, so no test lists the processes of the computer or opens a file. The Power BI sign-in manager is
    /// the real one, with substitutes for the Power BI service and Microsoft Entra ID, so no test sends a request
    /// to either or shows a sign-in window.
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
        services.AddSingleton(Substitute.For<IInstallationReader>());
        services.AddSingleton(Substitute.For<ISystemBeep>());
        services.AddSingleton<TestUpdateFeed>();
        services.AddTransient(provider => ActivatorUtilities.CreateInstance<UpdateCheckService>(
            provider,
            new HttpClient(provider.GetRequiredService<TestUpdateFeed>(), disposeHandler: false),
            new UpdateCheckOptions { FeedAddress = new Uri(TestUpdateFeed.Address) }));
        services.AddSingleton(Substitute.For<IPowerBIDesktopReportSource>());
        services.AddSingleton(Substitute.For<IPowerBIDesktopLauncher>());
        services.AddSingleton(Substitute.For<IPowerBIGlobalServiceClient>());
        services.AddSingleton(Substitute.For<IEntraSignInClient>());
        services.AddSingleton(Substitute.For<ISemanticModelSource>());
        services.AddSingleton<PowerBISignInManager>();

        return services;
    }
}
