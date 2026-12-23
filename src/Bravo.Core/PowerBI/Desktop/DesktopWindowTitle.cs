using System.Text.RegularExpressions;

namespace Bravo.Core.PowerBI.Desktop;

/// <summary>
/// The title of a Power BI Desktop window.
/// </summary>
/// <param name="ReportName">The title without the name of the application.</param>
/// <param name="MayBeLoading">
/// The title is empty or includes the name of the application, as it does until the report is loaded. A report that is
/// read-only or was never saved keeps the name of the application, and older versions add it to every title.
/// </param>
internal sealed partial record DesktopWindowTitle(string ReportName, bool MayBeLoading)
{
    // Power BI Desktop translates its window title. The dash before its name, and the spaces around the dash, depend on
    // the language, and a new version can change them:
    // https://github.com/sql-bi/Bravo/issues/476
    // https://github.com/sql-bi/Bravo/issues/510

    // English and most languages.
    private const string HyphenMinus = "\u002D";

    // German and others. Estonian and Lithuanian have no spaces around it.
    private const string EnDash = "\u2013";

    // Polish, Russian and Latvian. Latvian has a no-break space (U+00A0) before it, which "\s" also matches.
    private const string EmDash = "\u2014";

    // The part in parentheses is the release that Power BI Desktop for Report Server adds to its name, as in
    // "Power BI Desktop (May 2026)".
    [GeneratedRegex($@"\s*[{HyphenMinus}{EnDash}{EmDash}]\s*Power BI Desktop( \([^()]*\))?\z")]
    private static partial Regex ApplicationName { get; }

    public static DesktopWindowTitle Parse(string title)
    {
        var applicationName = ApplicationName.Match(title);

        return applicationName.Success
            ? new DesktopWindowTitle(title[..applicationName.Index], MayBeLoading: true)
            : new DesktopWindowTitle(title, MayBeLoading: title.Length == 0);
    }
}
