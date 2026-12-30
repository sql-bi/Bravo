using Bravo.Core.Policies;
using Bravo.Core.PowerBI.Desktop;
using Bravo.Core.PowerBI.Service;
using Bravo.Core.Telemetry;
using Bravo.Platform.Windows.Installation;
using Bravo.Platform.Windows.Policies;
using Bravo.Platform.Windows.PowerBI.Desktop;
using Bravo.Platform.Windows.PowerBI.Service;
using Microsoft.Extensions.DependencyInjection;

namespace Bravo.Platform.Windows;

internal static class ServiceCollectionExtensions
{
    public static IServiceCollection AddWindowsPlatform(this IServiceCollection services)
    {
        services.AddSingleton<IDesktopEngineClient, DesktopEngineClient>();
        services.AddSingleton<IDesktopInstanceDiscovery, DesktopInstanceDiscovery>();
        services.AddSingleton<IDesktopLauncher, DesktopLauncher>();
        services.AddSingleton<IInstallationSettings, RegistryInstallationSettings>();
        services.AddSingleton<IPolicyReader, RegistryPolicyReader>();
        services.AddSingleton<IServiceAccountProtector, ServiceAccountProtector>();

        return services;
    }
}
