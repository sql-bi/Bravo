using System;
using Bravo.Core.Telemetry;
using Bravo.Core.Updates;
using Bravo.Desktop.Diagnostics;
using Bravo.Desktop.WebView;
using Microsoft.Extensions.DependencyInjection;

namespace Bravo.Desktop.Telemetry;

internal static class TelemetryServiceCollectionExtensions
{
    /// <summary>
    /// Adds the telemetry of the host.
    /// </summary>
    /// <remarks>
    /// Call it before any other method that registers a hosted service: hosted services start in registration order
    /// and stop in reverse order, so <see cref="HostExceptionTelemetry"/> stops last and can still send the
    /// exceptions of the other services while they stop. <paramref name="developmentEndpoint"/> is the telemetry
    /// endpoint of a development build (<see cref="TelemetryOptions.For"/>).
    /// </remarks>
    public static IServiceCollection AddTelemetry(
        this IServiceCollection services,
        BuildIdentity identity,
        DataFolder dataFolder,
        TelemetrySession session,
        string? developmentEndpoint)
    {
        var options = TelemetryOptions.For(identity, dataFolder, developmentEndpoint);
        services.AddSingleton(options);
        services.AddSingleton(provider => TelemetryContext.Create(
            identity,
            session,
            provider.GetRequiredService<IInstallationReader>().Read(),
            WebViewRuntime.GetVersion()));
        services.AddSingleton(provider => provider.GetRequiredService<TelemetryContext>().ForPage(options.ConnectionString));
        services.AddSingleton<Func<PersonalNames>>(PersonalNames.OfCurrentUser);

        // HostExceptionTelemetry calls this factory only in a build that has a connection string.
        services.AddSingleton<Func<ITelemetryPipeline>>(
            () => TelemetryPipeline.Create(options.ConnectionString!, options.StorageFolder));
        services.AddSingleton<HostExceptionTelemetry>();
        services.AddSingleton<IExceptionTelemetry>(provider => provider.GetRequiredService<HostExceptionTelemetry>());
        services.AddHostedService(provider => provider.GetRequiredService<HostExceptionTelemetry>());
        services.AddHostedService<UnobservedTaskExceptionTelemetry>();

        return services;
    }
}
