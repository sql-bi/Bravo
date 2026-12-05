using System;
using System.IO;
using System.Linq;
using System.Reflection;
using Bravo.Core.Hosting;
using Bravo.Core.Telemetry;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Web.WebView2.Core;

namespace Bravo.Desktop.Telemetry;

internal static class TelemetryServiceCollectionExtensions
{
    /// <summary>
    /// The assembly metadata key for the Application Insights connection string. Only a release build has
    /// it.
    /// </summary>
    internal const string ConnectionStringMetadataName = "BravoTelemetryConnectionString";

    // The name of the telemetry storage directory, which is in the data directory.
    private const string StorageDirectoryName = "Telemetry";

    /// <summary>
    /// Adds the telemetry client and the values that all telemetry items in the run have in common.
    /// </summary>
    public static IServiceCollection AddTelemetry(this IServiceCollection services)
    {
        services.AddOptions<TelemetryOptions>().Configure<BravoHostEnvironment>((options, environment) =>
        {
            options.ConnectionString = GetConnectionString(typeof(TelemetryServiceCollectionExtensions).Assembly);
            options.StorageDirectory = Path.Combine(environment.AppDataDirectory, StorageDirectoryName);
        });
        services.AddSingleton(provider => TelemetryCommonProperties.Create(
            provider.GetRequiredService<BravoHostEnvironment>(),
            provider.GetRequiredService<TelemetrySession>(),
            provider.GetRequiredService<IInstallationReader>().ReadContext(),
            GetWebView2Version()));

        services.AddSingleton<ApplicationInsightsTelemetryClient>();
        services.AddSingleton<ITelemetryClient>(provider => provider.GetRequiredService<ApplicationInsightsTelemetryClient>());
        services.AddHostedService(provider => provider.GetRequiredService<ApplicationInsightsTelemetryClient>());

        return services;
    }

    /// <summary>
    /// Gets the Application Insights connection string that the build wrote to the assembly metadata.
    /// </summary>
    /// <returns>
    /// <see langword="null"/> for a development build, which doesn't contain the connection string and
    /// therefore can't send telemetry to the Application Insights resource that the releases use.
    /// </returns>
    internal static string? GetConnectionString(Assembly assembly)
    {
        var connectionString = assembly.GetCustomAttributes<AssemblyMetadataAttribute>()
            .FirstOrDefault(metadata => metadata.Key == ConnectionStringMetadataName)?.Value;

        return string.IsNullOrWhiteSpace(connectionString) ? null : connectionString;
    }

    // Returns the WebView2 Runtime version that the process would load, or null if none is installed or the
    // version can't be read. The version is only a telemetry property, so no failure to read it may stop the
    // host from starting.
    private static string? GetWebView2Version()
    {
        try
        {
            return CoreWebView2Environment.GetAvailableBrowserVersionString();
        }
        catch (Exception)
        {
            return null;
        }
    }
}
