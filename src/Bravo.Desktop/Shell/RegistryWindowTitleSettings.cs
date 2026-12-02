using System;
using System.IO;
using System.Security;
using Microsoft.Win32;

namespace Bravo.Desktop.Shell;

// 1.0.x reads the same value, so the key, the value name and the meaning of the value must not change.
/// <summary>
/// Reads the registry value that hides the version in the title of the main window.
/// </summary>
/// <remarks>
/// Users set it by hand: no MSI package and no option of the application writes it.
/// </remarks>
internal sealed class RegistryWindowTitleSettings : IWindowTitleSettings
{
    private const string KeyName = @"HKEY_CURRENT_USER\Software\SQLBI\Bravo";
    private const string ValueName = "applicationTitleVersionHidden";

    public bool IsVersionHidden
    {
        get
        {
            try
            {
                return IsVersionHiddenValue(Registry.GetValue(KeyName, ValueName, defaultValue: null));
            }
            catch (Exception exception) when (exception is SecurityException or IOException or UnauthorizedAccessException)
            {
                return false;
            }
        }
    }

    /// <summary>
    /// Returns <see langword="true"/> only for a DWORD value of 1, as 1.0.x does.
    /// </summary>
    /// <remarks>
    /// A missing value, another number or a value of another type shows the version.
    /// </remarks>
    internal static bool IsVersionHiddenValue(object? value)
    {
        return value is int hidden && hidden == 1;
    }
}
