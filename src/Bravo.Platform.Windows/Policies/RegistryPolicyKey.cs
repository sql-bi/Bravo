using Microsoft.Win32;

namespace Bravo.Platform.Windows.Policies;

/// <summary>
/// A registry key that the application reads policies from.
/// </summary>
/// <param name="Root">The registry hive of the key, such as <see cref="Registry.LocalMachine"/>.</param>
/// <param name="Name">The path of the key within the hive.</param>
public readonly record struct RegistryPolicyKey(RegistryKey Root, string Name)
{
    /// <summary>
    /// The full name of the key, including the hive, such as
    /// <c>HKEY_LOCAL_MACHINE\Software\Policies\SQLBI\Bravo\OptionSettings</c>.
    /// </summary>
    public string FullName => $@"{Root.Name}\{Name}";
}
