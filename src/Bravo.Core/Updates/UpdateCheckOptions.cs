using System;

namespace Bravo.Core.Updates;

/// <summary>
/// Options for the <see cref="UpdateCheckService"/>.
/// </summary>
public sealed class UpdateCheckOptions
{
    // Every installed version reads the update feed at this URL, so it must never change.
    /// <summary>
    /// Gets or sets the URL of the update feed, or <see langword="null"/> if the application has no update feed.
    /// Defaults to the update feed of the releases.
    /// </summary>
    public Uri? FeedAddress { get; set; } = new("https://bravorelease.blob.core.windows.net/bravo-public/currentversion.json");
}
