using System;
using Bravo.Core.Network;
using Bravo.Core.Settings;
using Bravo.Platform.Windows.Network;
using Microsoft.Extensions.DependencyInjection;

namespace Bravo.Desktop.Network;

internal static class NetworkServiceCollectionExtensions
{
    // The Windows Credential Manager target name that 1.0.x uses, "Bravo for Power BI/proxy". Do not change it:
    // credentials that a user stored with 1.0.x must still be found after the upgrade.
    private const string CredentialTargetName = Product.Name + "/proxy";

    // A development build has its own entry, so it neither reads nor overwrites the credentials of the installed
    // application.
    internal const string DevelopmentCredentialTargetName = Product.Name + " (development)/proxy";

    /// <summary>
    /// Registers the services that route the HTTP connections of the host through the proxy configured in the
    /// user settings, the credentials for proxy authentication, and the dialog that prompts the user for them.
    /// </summary>
    public static IServiceCollection AddNetwork(this IServiceCollection services, BuildIdentity identity)
    {
        var targetName = GetCredentialTargetName(identity);

        services.AddSingleton<IProxyCredentialStore>(
            provider => ActivatorUtilities.CreateInstance<WindowsProxyCredentialStore>(provider, targetName));
        services.AddSingleton<ProxyCredentials>();
        services.AddSingleton(SelectProxy);
        services.AddHostedService<ProxySelectionStartup>();

        // Every client created by IHttpClientFactory gets this primary handler, including clients that other
        // components register. No component has to configure the proxy, its credentials or the error mapping.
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
