using Microsoft.Win32;

namespace Bravo.Platform.Windows.Policies;

/// <summary>
/// Identifies a registry key that the application reads policies from.
/// </summary>
/// <param name="Root">The root key, such as <see cref="Registry.LocalMachine"/>.</param>
/// <param name="Name">The path of the key under the root key.</param>
public readonly record struct RegistryPolicyKey(RegistryKey Root, string Name)
{
    /// <summary>
    /// Gets the full name of the key, such as
    /// <c>HKEY_LOCAL_MACHINE\Software\Policies\SQLBI\Bravo\OptionSettings</c>.
    /// </summary>
    public string FullName => $@"{Root.Name}\{Name}";
}
