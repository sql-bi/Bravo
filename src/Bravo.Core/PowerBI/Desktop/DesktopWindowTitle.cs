using System.Text.RegularExpressions;

namespace Bravo.Core.PowerBI.Desktop;

/// <summary>
/// Represents the title of a Power BI Desktop window.
/// </summary>
/// <param name="ReportName">The title without the application name.</param>
/// <param name="MayBeLoading">
/// Indicates whether the report may still be loading. While it loads, the title is empty or includes the application
/// name. A report that is read-only or was never saved also keeps that name, and older versions always show it.
/// </param>
internal sealed partial record DesktopWindowTitle(string ReportName, bool MayBeLoading)
{
    // Power BI Desktop translates its window title. The dash before its name, and the spaces around the dash, depend on
    // the language, and a new version can change them:
    // https://github.com/sql-bi/Bravo/issues/476
    // https://github.com/sql-bi/Bravo/issues/510
    private const string HyphenMinus = "\u002D";
    private const string EnDash = "\u2013";
    private const string EmDash = "\u2014";

    // The part in parentheses is the release that Power BI Desktop for Report Server adds to its name, as in
    // "Power BI Desktop (May 2026)".
    [GeneratedRegex($@"\s*[{HyphenMinus}{EnDash}{EmDash}]\s*Power BI Desktop( \([^()]*\))?\z")]
    private static partial Regex ApplicationName { get; }

    public static DesktopWindowTitle Parse(string title)
    {
        var applicationName = ApplicationName.Match(title);
        var reportName = applicationName.Success ? title[..applicationName.Index] : title;
        var mayBeLoading = applicationName.Success || title.Length == 0;

        return new DesktopWindowTitle(reportName, mayBeLoading);
    }
}
