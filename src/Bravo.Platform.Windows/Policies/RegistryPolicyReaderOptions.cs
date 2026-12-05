using System.Collections.Generic;
using Microsoft.Win32;

namespace Bravo.Platform.Windows.Policies;

/// <summary>
/// Options for the <see cref="RegistryPolicyReader"/>.
/// </summary>
public sealed class RegistryPolicyReaderOptions
{
    /// <summary>
    /// Gets the registry keys to read, in order of precedence. Defaults to the policy key in
    /// <c>HKEY_LOCAL_MACHINE</c> followed by the same key in <c>HKEY_CURRENT_USER</c>.
    /// </summary>
    public IList<RegistryPolicyKey> Keys { get; } =
    [
        new(Registry.LocalMachine, RegistryPolicyReader.KeyName),
        new(Registry.CurrentUser, RegistryPolicyReader.KeyName),
    ];
}
