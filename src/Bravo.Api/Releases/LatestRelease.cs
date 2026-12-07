using Bravo.Core.Updates;

namespace Bravo.Api.Releases;

/// <summary>
/// The latest release in the update feed, with the URL of the release file for the running copy of the
/// application.
/// </summary>
public sealed record LatestRelease
{
    /// <summary>
    /// The version of the release as displayed to the user, such as <c>1.1.0</c>.
    /// </summary>
    public required string Version { get; init; }

    /// <summary>
    /// <see langword="true"/> if the release is newer than the running application; otherwise,
    /// <see langword="false"/>.
    /// </summary>
    public required bool IsNewer { get; init; }

    /// <summary>
    /// The absolute, percent-encoded URL of the release file for the running copy of the application. It's the
    /// MSI package of the same kind (per-machine or per-user, with or without the .NET runtime), or the ZIP
    /// archive for a copy that no MSI package installed.
    /// </summary>
    public required string DownloadAddress { get; init; }

    /// <summary>
    /// The absolute, percent-encoded URL of the release notes.
    /// </summary>
    public required string ReleaseNotesAddress { get; init; }

    internal static LatestRelease FromResult(UpdateCheckResult result)
    {
        // Display at most three components, such as 1.1.0. The fourth one, the revision, only distinguishes the
        // builds of a version. A version with two components is displayed as it is.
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
