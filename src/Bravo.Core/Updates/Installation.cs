namespace Bravo.Core.Updates;

/// <summary>
/// How a copy of the application was installed.
/// </summary>
/// <remarks>
/// The update check uses it to select the release file for that copy.
/// </remarks>
public enum Installation
{
    /// <summary>
    /// No MSI package installed the copy: it was extracted from the ZIP archive of a release, or it is the
    /// output of a build.
    /// </summary>
    /// <remarks>
    /// Its update is the ZIP archive.
    /// </remarks>
    None,

    PerMachine,

    PerUser,
}
