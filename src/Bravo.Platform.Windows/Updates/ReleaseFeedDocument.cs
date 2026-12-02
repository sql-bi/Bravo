using System;
using System.Text.Json;
using Bravo.Core.Browser;
using Bravo.Core.Errors;
using Bravo.Core.Updates;

namespace Bravo.Platform.Windows.Updates;

// Installed copies of 1.0.x read the same three members from the same feed, so their names and their JSON type
// cannot change. New-UpdateFeed and Confirm-UpdateFeed in release/Release.psm1 write the feed of a release and
// check it: change them together with this class.
/// <summary>
/// Parses the update feed: a JSON object with the string members <c>version</c>, <c>download</c> and
/// <c>changelog</c>.
/// </summary>
/// <remarks>
/// Other members, such as <c>channel</c>, are ignored. <c>version</c> must have two to four numeric parts.
/// <c>download</c> and <c>changelog</c> are opened in the default browser, so each must be a URL that
/// <see cref="TrustedSites"/> contains.
/// </remarks>
internal static class ReleaseFeedDocument
{
    /// <exception cref="BravoException">
    /// <see cref="ErrorCode.UpdateCheckFailed"/> when <paramref name="text"/> is not a valid update feed.
    /// </exception>
    public static PublishedRelease Parse(string text)
    {
        var release = TryParse(text);
        if (release is null)
        {
            throw new BravoException(ErrorCode.UpdateCheckFailed, "The update feed names no release.");
        }

        return release;
    }

    private static PublishedRelease? TryParse(string text)
    {
        JsonDocument document;
        try
        {
            document = JsonDocument.Parse(text);
        }
        catch (JsonException)
        {
            return null;
        }

        using (document)
        {
            var root = document.RootElement;
            if (root.ValueKind != JsonValueKind.Object)
            {
                return null;
            }

            if (!Version.TryParse(ReadText(root, "version"), out var version))
            {
                return null;
            }

            var download = ReadAddress(ReadText(root, "download"));
            var releaseNotes = ReadAddress(ReadText(root, "changelog"));
            if (download is null || releaseNotes is null)
            {
                return null;
            }

            return new PublishedRelease(version, download, releaseNotes);
        }
    }

    private static string? ReadText(JsonElement root, string name)
    {
        var isText = root.TryGetProperty(name, out var value) && value.ValueKind == JsonValueKind.String;

        return isText ? value.GetString() : null;
    }

    private static Uri? ReadAddress(string? text)
    {
        var isTrusted = Uri.TryCreate(text, UriKind.Absolute, out var address) && TrustedSites.Contains(address);

        return isTrusted ? address : null;
    }
}
