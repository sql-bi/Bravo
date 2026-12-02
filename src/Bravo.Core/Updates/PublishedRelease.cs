using System;

namespace Bravo.Core.Updates;

/// <summary>
/// The release that the update feed describes.
/// </summary>
/// <remarks>
/// <paramref name="Version"/> is the version in the feed: a release writes its four-part file version there.
/// <paramref name="Download"/> is the URL of the per-machine MSI package that includes the .NET runtime.
/// <paramref name="ReleaseNotes"/> is the URL of the release notes.
/// </remarks>
public sealed record PublishedRelease(Version Version, Uri Download, Uri ReleaseNotes);
