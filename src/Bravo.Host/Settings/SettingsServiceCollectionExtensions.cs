using Bravo.Core.Settings;
using Bravo.Core.Telemetry;
using Microsoft.Extensions.DependencyInjection;

namespace Bravo.Host.Settings;

internal static class SettingsServiceCollectionExtensions
{
    public static IServiceCollection AddSettings(this IServiceCollection services)
    {
        services.AddSingleton<UserSettingsFile>();
        services.AddSingleton<TelemetryConsent>();

        return services;
    }
}
