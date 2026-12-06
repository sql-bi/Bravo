using System;
using System.IO;
using System.Security;
using Bravo.Core.Browser;
using Bravo.Core.Files;
using Bravo.Core.Hosting;
using Bravo.Desktop.Files;
using Bravo.Platform.Windows.Browser;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Win32;

namespace Bravo.Desktop;

internal static class MainFormServiceCollectionExtensions
{
    // Users set this value by hand to hide the version in the main form title, for example before they
    // share their screen. No installer and no application option writes it. Every released version reads
    // the same value, so never change the key, the value name, or what the value means.
    private const string KeyName = @"Software\SQLBI\Bravo";
    private const string VersionHiddenValueName = "applicationTitleVersionHidden";

    /// <summary>
    /// Adds the main form, the dispatcher that gives services access to it, the file picker, and the browser
    /// launcher.
    /// </summary>
    public static IServiceCollection AddMainForm(this IServiceCollection services)
    {
        services.AddOptions<MainFormOptions>().Configure<BravoHostEnvironment>((options, environment) =>
        {
            // A development build doesn't read the installed application's settings.
            if (!environment.IsDevelopment())
            {
                options.ShowVersion = ReadShowVersion(KeyName);
            }
        });
        services.AddSingleton<IMainForm, MainForm>();
        services.AddSingleton<MainFormDispatcher>();
        services.AddSingleton<IFilePicker, FilePicker>();
        services.AddSingleton<IBrowserLauncher, DefaultBrowserLauncher>();

        return services;
    }

    /// <summary>
    /// Reads the registry value that hides the version in the main form title from the specified key of the
    /// current user.
    /// </summary>
    /// <returns>
    /// <see langword="false"/> only if the value is a <c>REG_DWORD</c> of 1. A missing key or value, any other
    /// number, and a value of another type show the version.
    /// </returns>
    internal static bool ReadShowVersion(string keyName)
    {
        try
        {
            using var key = Registry.CurrentUser.OpenSubKey(keyName);

            return key?.GetValue(VersionHiddenValueName) is not 1;
        }
        catch (Exception exception) when (exception is SecurityException or IOException or UnauthorizedAccessException)
        {
            return true;
        }
    }
}
