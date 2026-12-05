using System;
using Bravo.Core.Settings;
using Bravo.Platform.Windows.Settings;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;

namespace Bravo.Desktop.Settings;

internal static class SettingsServiceCollectionExtensions
{
    /// <summary>
    /// Adds the user settings store, which is backed by the settings file in the data directory.
    /// </summary>
    public static IServiceCollection AddUserSettings(this IServiceCollection services)
    {
        services.TryAddSingleton(TimeProvider.System);
        services.AddSingleton<FileUserSettingsStore>();
        services.AddSingleton<IUserSettingsStore>(provider => provider.GetRequiredService<FileUserSettingsStore>());

        return services;
    }
}
