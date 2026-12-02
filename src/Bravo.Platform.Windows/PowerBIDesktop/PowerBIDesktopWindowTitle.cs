using System;
using System.Collections.Immutable;

namespace Bravo.Platform.Windows.PowerBIDesktop;

/// <summary>
/// The title of the main window of Power BI Desktop.
/// </summary>
public static class PowerBIDesktopWindowTitle
{
    // The title is the report name alone when saving to OneDrive and SharePoint is on, else the PowerBIWindowTitle
    // resource: "{0} - {1}" in English, another separator in some languages
    // (https://github.com/sql-bi/Bravo/issues/476, https://github.com/sql-bi/Bravo/issues/510).
    // PowerBIDesktopWindowTitleTests checks this list against the resources of the Power BI Desktop installed from
    // the Microsoft Store.
    private static readonly ImmutableArray<string> s_suffixes =
    [
        " \u002D Power BI Desktop", // hyphen-minus
        " \u2013 Power BI Desktop", // en dash
        " \u2014 Power BI Desktop", // em dash
        "\u2013Power BI Desktop", // en dash without spaces
        "\u00A0\u2014 Power BI Desktop", // no-break space and em dash
    ];

    /// <summary>
    /// Returns the name of the report in <paramref name="windowTitle"/>: the title without the product name that
    /// can follow the name.
    /// </summary>
    /// <returns>
    /// <see langword="null"/> if the title is <see langword="null"/>, empty or white space.
    /// </returns>
    public static string? GetReportName(string? windowTitle)
    {
        if (string.IsNullOrWhiteSpace(windowTitle))
        {
            return null;
        }

        var title = windowTitle.Trim();
        foreach (var suffix in s_suffixes)
        {
            // Only the last suffix in the title is removed, so a report name that contains a suffix keeps it. A
            // title that is a report name alone, ending with a suffix, cannot be told apart from a title with the
            // suffix.
            var index = title.LastIndexOf(suffix, StringComparison.Ordinal);
            if (index > 0 && IsEndOfTitle(title.AsSpan(index + suffix.Length)))
            {
                return title[..index];
            }
        }

        return title;
    }

    private static bool IsEndOfTitle(ReadOnlySpan<char> afterSuffix)
    {
        // The edition for Power BI Report Server appends its release to the product name, as in
        // "Power BI Desktop (September 2025)":
        // https://learn.microsoft.com/power-bi/report-server/install-powerbi-desktop#verify-youre-using-the-correct-version
        return afterSuffix.IsEmpty || (afterSuffix.StartsWith(" (", StringComparison.Ordinal) && afterSuffix.EndsWith(')'));
    }
}
