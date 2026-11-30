using System;
using System.IO;
using Bravo.Core.Settings;
using Bravo.Platform.Windows.Settings;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;

namespace Bravo.Desktop.Settings;

internal static class SettingsServiceCollectionExtensions
{
    // The file name that 1.0.x uses, in the same data folder. Do not change it: both versions must read and
    // write the same file, so that the settings survive an upgrade and a downgrade.
    private const string FileName = "usersettings.json";

    /// <summary>
    /// Registers the user settings store, backed by the settings file in the data folder, and the hosted service
    /// that reads the file at host startup.
    /// </summary>
    public static IServiceCollection AddUserSettings(this IServiceCollection services, DataFolder dataFolder)
    {
        var path = GetFilePath(dataFolder);

        services.TryAddSingleton(TimeProvider.System);
        services.AddSingleton<FileReplacer>();
        services.AddSingleton(provider => ActivatorUtilities.CreateInstance<FileUserSettingsStore>(provider, path));
        services.AddSingleton<IUserSettingsStore>(provider => provider.GetRequiredService<FileUserSettingsStore>());
        services.AddHostedService<SettingsReadFailureNotice>();

        return services;
    }

    /// <summary>
    /// Returns the path of the settings file in <paramref name="dataFolder"/>.
    /// </summary>
    public static string GetFilePath(DataFolder dataFolder)
    {
        ArgumentNullException.ThrowIfNull(dataFolder);

        return Path.Combine(dataFolder.Path, FileName);
    }
}
