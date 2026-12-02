using System;

namespace Bravo.Core.Updates;

/// <summary>
/// The result of an update check.
/// </summary>
/// <remarks>
/// <paramref name="Version"/> is the version in the update feed. <paramref name="IsNewer"/> is
/// <see langword="true"/> when that version is greater than the file version of the running build.
/// <paramref name="DownloadAddress"/> is the URL of the release file for the running copy of the application,
/// which is not always the URL in the feed.
/// </remarks>
public sealed record UpdateCheckResult(Version Version, bool IsNewer, Uri DownloadAddress, Uri ReleaseNotesAddress);
