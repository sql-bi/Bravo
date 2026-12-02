using System;

namespace Bravo.Platform.Windows.Policies;

/// <summary>
/// Thrown when a policy registry key exists but cannot be read.
/// </summary>
/// <remarks>
/// The application must not start in that case: it would run without the restrictions that an administrator may
/// have configured in that key.
/// </remarks>
public sealed class PolicyReadException : Exception
{
    public PolicyReadException(string keyName, Exception innerException)
        : base($"The policies of the key {keyName} cannot be read.", innerException)
    {
        KeyName = keyName;
    }

    /// <summary>
    /// The full name of the key that cannot be read, such as
    /// <c>HKEY_LOCAL_MACHINE\Software\Policies\SQLBI\Bravo\OptionSettings</c>.
    /// </summary>
    public string KeyName { get; }
}
