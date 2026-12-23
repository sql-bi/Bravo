using Bravo.Core.Policies;
using Bravo.Core.Telemetry;
using Bravo.Platform.Windows.Installation;
using Bravo.Platform.Windows.Policies;
using Microsoft.Extensions.DependencyInjection;

namespace Bravo.Platform.Windows;

internal static class ServiceCollectionExtensions
{
    public static IServiceCollection AddWindowsPlatform(this IServiceCollection services)
    {
        services.AddSingleton<IInstallationSettings, RegistryInstallationSettings>();
        services.AddSingleton<IPolicyReader, RegistryPolicyReader>();

        return services;
    }
}
