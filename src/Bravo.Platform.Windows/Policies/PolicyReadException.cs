using System;

namespace Bravo.Platform.Windows.Policies;

/// <summary>
/// The exception that is thrown when a policy registry key exists but can't be read.
/// </summary>
/// <remarks>
/// The application doesn't run in that case. It would otherwise run without the restrictions that an
/// administrator might have configured in that key.
/// </remarks>
public sealed class PolicyReadException : Exception
{
    public PolicyReadException(string keyName, Exception innerException)
        : base($"The policy registry key '{keyName}' cannot be read.", innerException)
    {
        KeyName = keyName;
    }

    /// <summary>
    /// Gets the full name of the key that can't be read, such as
    /// <c>HKEY_LOCAL_MACHINE\Software\Policies\SQLBI\Bravo\OptionSettings</c>.
    /// </summary>
    public string KeyName { get; }
}
