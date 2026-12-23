using Bravo.Core.Settings;
using Bravo.Core.Telemetry;
using Microsoft.Extensions.DependencyInjection;

namespace Bravo.Host.Settings;

internal static class SettingsServiceCollectionExtensions
{
    /// <summary>
    /// Adds the user's settings and <see cref="TelemetryConsent"/>. The program that runs the host must add an
    /// <see cref="IInstallationSettings"/>.
    /// </summary>
    public static IServiceCollection AddSettings(this IServiceCollection services)
    {
        services.AddSingleton<UserSettingsFile>();
        services.AddSingleton<TelemetryConsent>();

        return services;
    }
}
