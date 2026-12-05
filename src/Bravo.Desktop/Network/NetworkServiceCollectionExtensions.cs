using System.Threading;
using Bravo.Core.Network;
using Bravo.Core.Settings;
using Bravo.Platform.Windows.Network;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace Bravo.Desktop.Network;

internal static class NetworkServiceCollectionExtensions
{
    /// <summary>
    /// Adds the proxy that the user settings specify, the proxy credentials with the store and the prompt for
    /// them, and the message handler that every <see cref="System.Net.Http.IHttpClientFactory"/> client uses.
    /// </summary>
    /// <remarks>
    /// The proxy is created from the user settings when <see cref="ApplicationProxy"/> is first resolved, and
    /// it doesn't change afterward.
    /// </remarks>
    public static IServiceCollection AddNetwork(this IServiceCollection services)
    {
        services.AddOptions<WindowsProxyCredentialStoreOptions>();
        services.AddSingleton<IProxyCredentialStore>(provider => new WindowsProxyCredentialStore(
            provider.GetRequiredService<IOptions<WindowsProxyCredentialStoreOptions>>().Value,
            provider.GetRequiredService<ILogger<WindowsProxyCredentialStore>>()));
        services.AddSingleton<ProxyCredentials>();
        services.AddSingleton(provider => ApplicationProxy.Create(provider.GetRequiredService<IUserSettingsStore>().Current.Proxy));

        // Every client that IHttpClientFactory creates gets this primary handler, including a client that a
        // library registers. No other code has to configure the proxy, its credentials, or the error codes.
        // The handler closes its pooled connections after two minutes, which picks up DNS changes, so the
        // factory doesn't have to replace the handler for that.
        // https://learn.microsoft.com/dotnet/core/extensions/httpclient-factory#using-ihttpclientfactory-together-with-socketshttphandler
        services.ConfigureHttpClientDefaults(http => http
            .ConfigurePrimaryHttpMessageHandler(provider =>
                provider.GetRequiredService<ApplicationProxy>().CreateHandler(provider.GetRequiredService<ProxyCredentials>()))
            .SetHandlerLifetime(Timeout.InfiniteTimeSpan));

        services.AddSingleton<IProxyCredentialPrompt, ProxyCredentialPrompt>();
        services.AddTransient<ProxyCredentialProvider>();

        return services;
    }
}
