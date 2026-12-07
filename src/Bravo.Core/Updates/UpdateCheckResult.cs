using System;

namespace Bravo.Core.Updates;

/// <summary>
/// Represents the result of an update check.
/// </summary>
public sealed record UpdateCheckResult
{
    /// <summary>
    /// Gets the version of the release in the update feed.
    /// </summary>
    public required Version Version { get; init; }

    /// <summary>
    /// Gets a value that indicates whether the release is newer than the running application.
    /// </summary>
    public required bool IsNewer { get; init; }

    /// <summary>
    /// Gets the URL of the release file for this copy of the application.
    /// </summary>
    public required Uri DownloadAddress { get; init; }

    /// <summary>
    /// Gets the URL of the release notes.
    /// </summary>
    public required Uri ReleaseNotesAddress { get; init; }
}
