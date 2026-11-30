namespace Bravo.Core.Updates;

/// <summary>
/// How a copy of the application was installed. The update check uses it to select the release file for that
/// copy.
/// </summary>
public enum Installation
{
    /// <summary>
    /// No MSI package installed the copy: it was extracted from the ZIP archive of a release, or it is the
    /// output of a build. Its update is the ZIP archive.
    /// </summary>
    None,

    PerMachine,

    PerUser,
}
