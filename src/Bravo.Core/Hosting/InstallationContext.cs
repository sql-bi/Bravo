namespace Bravo.Core.Hosting;

/// <summary>
/// Specifies the Windows Installer context in which the application was installed.
/// </summary>
public enum InstallationContext
{
    /// <summary>
    /// The application wasn't installed by an MSI package. It was extracted from a release ZIP archive, or it's
    /// build output.
    /// </summary>
    None,

    PerMachine,

    PerUser,
}
