using System.Text.RegularExpressions;

namespace Bravo.Desktop.Telemetry;

/// <summary>
/// Redacts the text that Analysis Services and other libraries mark as sensitive in their messages with the tags
/// <![CDATA[<pii>, <oii>, <euii>, <eupi> and <conn>]]>: the text inside a tag becomes <c>[REDACTED]</c>.
/// </summary>
internal static partial class SensitiveTags
{
    // web/helpers/utils.ts removes the same tags when the web UI copies an error message: change the list there
    // too. SensitiveTagsTests.TagNames_MatchTheTagsThatThePageRemovesWhenItCopiesAMessage fails when the two
    // lists differ.
    internal const string TagNames = "pii|oii|euii|eupi|conn";

    private const string RedactedText = "[REDACTED]";

    public static string Redact(string text)
    {
        try
        {
            return TagRegex().Replace(text, $"<$1>{RedactedText}</$1>");
        }
        catch (RegexMatchTimeoutException)
        {
            // The regular expression timed out after one second, for example on a text with many unclosed tags.
            // The whole text is replaced with "[REDACTED]", because the unredacted text could contain sensitive data.
            return RedactedText;
        }
    }

    [GeneratedRegex(@"<(" + TagNames + @")>(.*?)</\1>", RegexOptions.IgnoreCase | RegexOptions.Singleline, matchTimeoutMilliseconds: 1000)]
    private static partial Regex TagRegex();
}
