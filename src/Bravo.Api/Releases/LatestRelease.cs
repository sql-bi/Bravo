using Bravo.Core.Updates;

namespace Bravo.Api.Releases;

// Public, like every type that the API sends or receives: validation and the OpenAPI descriptions are generated
// only for public types.
/// <summary>
/// The latest release in the update feed, with the download URL for the running copy of the application.
/// </summary>
public sealed record LatestRelease
{
    /// <summary>
    /// The version of the release in the form shown to the user, such as <c>1.1.0</c>.
    /// </summary>
    public required string Version { get; init; }

    /// <summary>
    /// Whether the release is newer than the running application.
    /// </summary>
    public required bool IsNewer { get; init; }

    /// <summary>
    /// The absolute, percent-encoded URL of the release file for the running copy of the application: the MSI
    /// package of the same kind (per machine or per user, with or without the .NET runtime), or the ZIP archive
    /// for a copy that no MSI package installed.
    /// </summary>
    public required string DownloadAddress { get; init; }

    /// <summary>
    /// The absolute, percent-encoded URL of the release notes.
    /// </summary>
    public required string ReleaseNotesAddress { get; init; }

    internal static LatestRelease FromResult(UpdateCheckResult result)
    {
        // The user sees at most three parts of the version, such as 1.1.0. The fourth part, Version.Revision,
        // only distinguishes the builds of one version. A version with two parts is shown as it is.
        var version = result.Version.Build < 0 ? result.Version.ToString(2) : result.Version.ToString(3);

        return new LatestRelease
        {
            Version = version,
            IsNewer = result.IsNewer,
            DownloadAddress = result.DownloadAddress.AbsoluteUri,
            ReleaseNotesAddress = result.ReleaseNotesAddress.AbsoluteUri,
        };
    }
}
