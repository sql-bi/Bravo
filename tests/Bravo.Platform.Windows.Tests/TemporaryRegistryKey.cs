using System;
using System.IO;
using Microsoft.Win32;

namespace Bravo.Platform.Windows.Tests;

/// <summary>
/// A registry key that's deleted when the test ends. It takes the place of HKEY_LOCAL_MACHINE or HKEY_CURRENT_USER, so
/// that tests never touch the computer's real settings.
/// </summary>
internal sealed class TemporaryRegistryKey : IDisposable
{
    private readonly string _path = @"Software\Bravo.Tests-" + Path.GetRandomFileName();

    public TemporaryRegistryKey()
    {
        Key = Registry.CurrentUser.CreateSubKey(_path);
    }

    public RegistryKey Key { get; }

    public void Dispose()
    {
        Key.Dispose();
        Registry.CurrentUser.DeleteSubKeyTree(_path);
    }
}
