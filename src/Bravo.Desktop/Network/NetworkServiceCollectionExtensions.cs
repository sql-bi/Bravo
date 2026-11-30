using System;
using Bravo.Core.Network;
using Bravo.Core.Settings;
using Bravo.Platform.Windows.Network;
using Microsoft.Extensions.DependencyInjection;

namespace Bravo.Desktop.Network;

internal static class NetworkServiceCollectionExtensions
{
    // The target name of 1.0.x in the Windows Credential Manager, "Bravo for Power BI/proxy". It never changes:
    // the credentials that a user entered in 1.0.x are found after the upgrade.
    private const string CredentialTargetName = Product.Name + "/proxy";

    // A development build keeps its own, and neither reads nor replaces the ones of the installed application.
    internal const string DevelopmentCredentialTargetName = Product.Name + " (development)/proxy";

    /// <summary>
    /// Adds what takes the connections of the host through the proxy of the settings of the user, with the
    /// credentials for a proxy server that asks for them, and the dialog that asks the user for those
    /// credentials.
    /// </summary>
    public static IServiceCollection AddNetwork(this IServiceCollection services, BuildIdentity identity)
    {
        var targetName = GetCredentialTargetName(identity);

        services.AddSingleton<IProxyCredentialStore>(
            provider => ActivatorUtilities.CreateInstance<WindowsProxyCredentialStore>(provider, targetName));
        services.AddSingleton<ProxyCredentials>();
        services.AddSingleton(SelectProxy);
        services.AddHostedService<ProxySelectionStartup>();

        // Every client of IHttpClientFactory gets this primary handler, also a client that another component
        // registers: no component has to ask for the proxy, its credentials or the codes of a failure.
        // https://learn.microsoft.com/dotnet/api/microsoft.extensions.dependencyinjection.httpclientfactoryservicecollectionextensions.configurehttpclientdefaults
        services.ConfigureHttpClientDefaults(http => http.ConfigurePrimaryHttpMessageHandler(CreateHandler));

        services.AddSingleton<IProxyCredentialDialog, ProxyCredentialDialog>();
        services.AddTransient<ProxyCredentialsPrompt>();

        return services;
    }

    public static string GetCredentialTargetName(BuildIdentity identity)
    {
        ArgumentNullException.ThrowIfNull(identity);

        return identity.IsDevelopmentBuild ? DevelopmentCredentialTargetName : CredentialTargetName;
    }

    private static ProxySelection SelectProxy(IServiceProvider provider)
    {
        var settings = provider.GetRequiredService<IUserSettingsStore>();

        return ProxySelection.For(settings.Current.Proxy);
    }

    private static NetworkFailureHandler CreateHandler(IServiceProvider provider)
    {
        var selection = provider.GetRequiredService<ProxySelection>();
        var credentials = provider.GetRequiredService<ProxyCredentials>();

        return selection.CreateHandler(credentials);
    }
}
