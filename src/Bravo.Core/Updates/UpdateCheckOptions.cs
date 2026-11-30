using System;

namespace Bravo.Core.Updates;

/// <summary>
/// The properties of the running build that the update check uses.
/// </summary>
public sealed record UpdateCheckOptions
{
    /// <summary>
    /// The URL of the update feed, or <see langword="null"/> for a build that has no update feed: its check
    /// fails with <c>UpdateCheckFailed</c>.
    /// </summary>
    public Uri? FeedAddress { get; init; }

    /// <summary>
    /// The four-part file version of the running build. The check compares it with the version in the update
    /// feed.
    /// </summary>
    public required Version FileVersion { get; init; }

    /// <summary>
    /// Whether the running build is self-contained: it includes the .NET runtime. The check then selects a
    /// release file that includes the runtime too.
    /// </summary>
    public required bool IncludesRuntime { get; init; }
}
