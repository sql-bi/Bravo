using System;
using System.IO;
using System.Security;
using Microsoft.Win32;

namespace Bravo.Desktop.Shell;

/// <summary>
/// Reads the app mode from the registry value <c>AppsUseLightTheme</c> of the current user.
/// </summary>
internal sealed class RegistrySystemAppMode : ISystemAppMode
{
    // Application.SystemColorMode is not used: Windows Forms supports it on Windows 11 only, and on an earlier
    // Windows it returns Classic, the light mode, whatever the app mode is.
    // https://learn.microsoft.com/dotnet/api/system.windows.forms.application.systemcolormode
    //
    // Chromium, the browser engine of WebView2, computes prefers-color-scheme from the same registry value, so
    // with Theme.Auto the title bar and the web UI have the same color scheme.
    // https://github.com/chromium/chromium/blob/main/ui/native_theme/os_settings_provider_win.cc
    private const string KeyName = @"HKEY_CURRENT_USER\Software\Microsoft\Windows\CurrentVersion\Themes\Personalize";
    private const string ValueName = "AppsUseLightTheme";

    public bool IsDark
    {
        get
        {
            try
            {
                return IsDarkValue(Registry.GetValue(KeyName, ValueName, defaultValue: null));
            }
            catch (Exception exception) when (exception is SecurityException or IOException or UnauthorizedAccessException)
            {
                return false;
            }
        }
    }

    /// <summary>
    /// Returns whether <paramref name="value"/>, the registry value, means the dark mode: only a DWORD of 0
    /// does.
    /// </summary>
    /// <remarks>
    /// A missing value, as on a Windows version without the setting, means the light mode.
    /// </remarks>
    internal static bool IsDarkValue(object? value)
    {
        return value is int usesLightTheme && usesLightTheme == 0;
    }
}
