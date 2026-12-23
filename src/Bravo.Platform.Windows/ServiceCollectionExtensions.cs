using Bravo.Core.Telemetry;
using Bravo.Platform.Windows.Installation;
using Microsoft.Extensions.DependencyInjection;

namespace Bravo.Platform.Windows;

internal static class ServiceCollectionExtensions
{
    public static IServiceCollection AddWindowsPlatform(this IServiceCollection services)
    {
        services.AddSingleton<IInstallationSettings, RegistryInstallationSettings>();

        return services;
    }
}
