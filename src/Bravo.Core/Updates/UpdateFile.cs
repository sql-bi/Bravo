using System;
using System.IO;

namespace Bravo.Core.Updates;

// Installed copies of 1.0.x derive the file name with the same suffixes, and so will installed copies of this
// version: every release must publish its six files under these names. Get-RequestedFileName in
// release/Release.psm1 derives the same names to check a release. Change both together, and only when no
// installed copy derives the old names any longer.
/// <summary>
/// Derives the download URL of the release file for a copy of the application from the one URL in the update
/// feed, which is for the per-machine MSI package that includes the .NET runtime.
/// </summary>
public static class UpdateFile
{
    private const string WithoutRuntimeSuffix = "-frameworkdependent";
    private const string PerUserSuffix = "-userinstaller";
    private const string ArchiveSuffix = "-portable";
    private const string ArchiveExtension = ".zip";

    /// <summary>
    /// Returns the URL of the release file for the copy that <paramref name="installation"/> and
    /// <paramref name="includesRuntime"/> describe.
    /// </summary>
    /// <remarks>
    /// It is <paramref name="download"/>, the URL from the update feed, with another file name. For example,
    /// <c>Bravo.1.1.0.x64.msi</c> becomes <c>Bravo.1.1.0.x64-frameworkdependent-userinstaller.msi</c> for a
    /// per-user installation without the .NET runtime, and <c>Bravo.1.1.0.x64-portable.zip</c> for a copy with
    /// the runtime that no MSI package installed.
    /// </remarks>
    public static Uri GetAddress(Uri download, Installation installation, bool includesRuntime)
    {
        ArgumentNullException.ThrowIfNull(download);

        var path = download.LocalPath;
        var extension = Path.GetExtension(path);
        var name = path[..^extension.Length];

        if (!includesRuntime)
        {
            name += WithoutRuntimeSuffix;
        }

        if (installation == Installation.PerUser)
        {
            name += PerUserSuffix;
        }
        else if (installation == Installation.None)
        {
            name += ArchiveSuffix;
            extension = ArchiveExtension;
        }

        return new UriBuilder(download) { Path = name + extension }.Uri;
    }
}
