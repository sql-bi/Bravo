using System;
using System.IO;
using Bravo.Api;
using Bravo.Core.Network;
using Bravo.Desktop.Telemetry;
using Bravo.Platform.Windows.Network;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;

namespace Bravo.Desktop.WebView;

internal static class WebViewServiceCollectionExtensions
{
    /// <summary>
    /// The folder of the web UI, next to the executable.
    /// </summary>
    /// <remarks>
    /// The installer puts the static files and the release bundle there; a development build copies
    /// <c>web/wwwroot</c> (see <c>Bravo.Desktop.csproj</c>).
    /// </remarks>
    private const string ContentFolderName = "wwwroot";

    /// <summary>
    /// The WebView2 user data folder, inside the data folder.
    /// </summary>
    /// <remarks>
    /// It is not the folder that 1.0.x used, <c>.temp</c> in the same data folder, which this application neither
    /// reads nor deletes.
    /// </remarks>
    private const string UserDataFolderName = "WebView2";

    /// <summary>
    /// Registers <see cref="WebViewHost"/> with its dependencies, and adds <see cref="PageAddress.Origin"/> to
    /// the origins that the API allows.
    /// </summary>
    public static IServiceCollection AddWebView(this IServiceCollection services, BuildIdentity identity, DataFolder dataFolder)
    {
        var options = new WebViewOptions
        {
            UserDataFolder = Path.Combine(dataFolder.Path, UserDataFolderName),
            ContentFolder = Path.Combine(AppContext.BaseDirectory, ContentFolderName),
            AreDeveloperToolsEnabled = identity.IsDevelopmentBuild,
        };

        services.TryAddSingleton(TimeProvider.System);
        services.AddSingleton(options);
        services.AddSingleton(CreateProxy);
        services.AddSingleton(new WebViewFailurePolicyOptions());
        services.AddSingleton<WebViewFailurePolicy>();
        services.AddSingleton<WebViewHost>();

        // The web UI (https://bravo.invalid) and the API (http://127.0.0.1:<port>) have different origins, so
        // every request of the web UI to the API is cross-origin: WebView2 lets the web UI read a response
        // only if the CORS policy of the API allows its origin.
        services.Configure<ApiOptions>(api => api.AllowedOrigins.Add(PageAddress.Origin));

        return services;
    }

    private static WebViewProxy CreateProxy(IServiceProvider provider)
    {
        // The telemetry ingestion endpoint is the only server outside the computer that the web UI calls.
        return new WebViewProxy(
            provider.GetRequiredService<ProxySelection>(),
            provider.GetRequiredService<ProxyCredentials>(),
            provider.GetRequiredService<TelemetryOptions>().IngestionEndpoint);
    }
}
