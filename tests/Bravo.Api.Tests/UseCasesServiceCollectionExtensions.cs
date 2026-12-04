using System;
using Bravo.Api.Diagnostics;
using Bravo.Core.Browser;
using Bravo.Core.Files;
using Bravo.Core.Network;
using Bravo.Core.Policies;
using Bravo.Core.PowerBI.Desktop;
using Bravo.Core.PowerBI.Service;
using Bravo.Core.Settings;
using Bravo.Core.Telemetry;
using Bravo.Core.Updates;
using Microsoft.Extensions.DependencyInjection;
using NSubstitute;

namespace Bravo.Api.Tests;

internal static class UseCasesServiceCollectionExtensions
{
    /// <summary>
    /// Registers the use cases that the routes call, as the application registers them, with substitutes for
    /// everything outside the process: no HTTP request is sent, no sound is played, no browser, dialog or file is
    /// opened, no credentials are stored, no telemetry is sent, the processes of the computer are not read, and no
    /// account signs in.
    /// </summary>
    /// <param name="services">The services of the API.</param>
    /// <param name="policies">
    /// The policies that an administrator configured, as the application reads them at startup; none by default.
    /// </param>
    /// <param name="telemetry">
    /// The telemetry settings that the web UI receives; by default, those of a build that sends no telemetry.
    /// </param>
    public static IServiceCollection AddUseCasesOfTheTests(
        this IServiceCollection services,
        ApplicationPolicies? policies = null,
        PageTelemetry? telemetry = null)
    {
        services.AddSingleton(TestApi.Application);
        services.AddSingleton(policies ?? ApplicationPolicies.None);
        services.AddSingleton<InMemoryUserSettingsStore>();
        services.AddSingleton<IUserSettingsStore>(provider => provider.GetRequiredService<InMemoryUserSettingsStore>());

        services.AddSingleton(new UpdateCheckOptions
        {
            FeedAddress = new Uri("https://feed.bravo.test/currentversion.json"),
            FileVersion = new Version(1, 2, 3, 4),
            IncludesRuntime = true,
        });
        services.AddSingleton(Substitute.For<IReleaseFeed>());
        services.AddSingleton(Substitute.For<IInstallationReader>());
        services.AddSingleton(Substitute.For<ISystemBeep>());
        services.AddTransient<UpdateCheck>();

        services.AddSingleton(Substitute.For<IBrowserLauncher>());

        services.AddSingleton(Substitute.For<IFileChooser>());

        services.AddSingleton(Substitute.For<IDesktopReportSource>());
        services.AddSingleton(Substitute.For<IDesktopFileLauncher>());
        services.AddTransient<DesktopReportOpening>();

        services.AddSingleton(Substitute.For<IServiceDiscovery>());
        services.AddSingleton(Substitute.For<IEntraSignInClient>());
        services.AddSingleton(Substitute.For<ISemanticModelSource>());
        services.AddSingleton(Substitute.For<IAccountPictureSource>());
        services.AddSingleton<ServiceSessionStore>();
        services.AddSingleton<SignInMethodSelector>();
        services.AddSingleton<SemanticModelCatalog>();
        services.AddTransient<ServiceSignIn>();
        services.AddTransient<ServiceSignOut>();
        services.AddTransient<AccountPicture>();

        services.AddSingleton(Substitute.For<IExceptionTelemetry>());
        services.AddSingleton(telemetry ?? TestApi.PageTelemetry);

        services.AddSingleton(Substitute.For<IProxyCredentialDialog>());
        services.AddSingleton(Substitute.For<IProxyCredentialStore>());
        services.AddTransient<ProxyCredentialsPrompt>();

        // The log buffer. No logger writes to it in the tests: a test adds the log records that it reads.
        services.AddSingleton(new LogBuffer());

        return services;
    }
}
