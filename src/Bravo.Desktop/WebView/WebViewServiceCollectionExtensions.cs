using System;
using System.IO;
using Bravo.Api;
using Bravo.Core.Hosting;
using Bravo.Core.Network;
using Bravo.Core.Telemetry;
using Bravo.Platform.Windows.Network;
using Microsoft.ApplicationInsights.Extensibility;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;

namespace Bravo.Desktop.WebView;

internal static class WebViewServiceCollectionExtensions
{
    // The name of the WebView2 user data folder, which is in the data directory.
    private const string UserDataFolderName = "WebView2";

    // The installer puts the web UI in this directory, next to the executable.
    private const string ContentDirectoryName = "wwwroot";
    private const string HostPageFileName = "index.html";

    /// <summary>
    /// Adds the <see cref="WebViewManager"/> and its services, and adds the web UI origin to the origins that
    /// the API allows.
    /// </summary>
    public static IServiceCollection AddWebView(this IServiceCollection services)
    {
        services.AddOptions<WebViewOptions>().Configure<BravoHostEnvironment>((options, environment) =>
        {
            options.UserDataFolder = Path.Combine(environment.AppDataDirectory, UserDataFolderName);
            options.HostPage = Path.Combine(environment.ContentRootPath, ContentDirectoryName, HostPageFileName);
        });

        // The telemetry ingestion endpoint is the only server outside the computer that the web UI calls.
        services.AddSingleton(provider => new WebViewProxy(
            provider.GetRequiredService<ApplicationProxy>(),
            provider.GetRequiredService<ProxyCredentials>(),
            GetIngestionEndpoint(provider.GetRequiredService<IOptions<TelemetryOptions>>().Value)));
        services.AddSingleton<WebViewRecoveryLimiter>();
        services.AddSingleton<WebViewManager>();

        // The web UI and the API have different origins, so every request from the web UI is cross-origin, and
        // the API's CORS policy must allow the web UI origin.
        services.Configure<ApiOptions>(api => api.AllowedOrigins.Add(WebViewManager.AppOrigin));

        return services;
    }

    // Returns the endpoint that the Application Insights SDK sends to for the connection string, or null if
    // the build has no connection string. For a connection string without an ingestion endpoint, that's the
    // SDK's default endpoint.
    private static Uri? GetIngestionEndpoint(TelemetryOptions options)
    {
        if (options.ConnectionString is null)
        {
            return null;
        }

        try
        {
            using var configuration = new TelemetryConfiguration { ConnectionString = options.ConnectionString };

            return configuration.EndpointContainer.Ingestion;
        }
        catch (Exception)
        {
            // The SDK rejects the connection string. The telemetry client logs that failure, and the web UI
            // then has no server to send to.
            return null;
        }
    }
}
