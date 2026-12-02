using System;
using System.Globalization;
using Bravo.Core.Application;
using Bravo.Core.Updates;
using Bravo.Platform.Windows.Updates;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;

namespace Bravo.Desktop.Hosting;

internal static class HostingServiceCollectionExtensions
{
    // 5 seconds is also the time that Windows gives an application to respond to WM_ENDSESSION
    // (https://learn.microsoft.com/windows/win32/shutdown/shutdown-changes-for-windows-vista). A process that
    // starts during the stop retries for longer than this: see SingleInstanceOptions.ArbitrationTimeout.
    /// <summary>
    /// The time that the hosted services have to stop after the main window closes.
    /// </summary>
    private static readonly TimeSpan s_shutdownTimeout = TimeSpan.FromSeconds(5);

    public static IServiceCollection AddDesktopLifetime(this IServiceCollection services)
    {
        // The builder has already registered ConsoleLifetime. The host resolves one IHostLifetime, the last
        // one registered, so this registration replaces it.
        services.AddSingleton<IHostLifetime, DesktopHostLifetime>();
        services.Configure<HostOptions>(options => options.ShutdownTimeout = s_shutdownTimeout);

        return services;
    }

    /// <summary>
    /// Registers the <see cref="ApplicationInfo"/> that <c>GET /application</c> returns: the version, whether
    /// the build is a development build, and <see cref="CultureInfo.CurrentCulture"/> of the calling thread,
    /// which is the regional format of the Windows user.
    /// </summary>
    public static IServiceCollection AddApplicationInfo(this IServiceCollection services, BuildIdentity identity)
    {
        var application = new ApplicationInfo
        {
            Version = identity.Version,
            Culture = CultureInfo.CurrentCulture,
            IsDevelopmentBuild = identity.IsDevelopmentBuild,
        };
        services.AddSingleton(application);

        return services;
    }

    /// <summary>
    /// Registers the reader of the installation record that an MSI package writes to the registry.
    /// </summary>
    /// <remarks>
    /// The update check uses the record to select the release file for this copy, and the user settings take their
    /// initial telemetry choice from it.
    /// </remarks>
    public static IServiceCollection AddInstallation(this IServiceCollection services)
    {
        services.AddSingleton<IInstallationReader>(new RegistryInstallationReader(AppContext.BaseDirectory));

        return services;
    }
}
