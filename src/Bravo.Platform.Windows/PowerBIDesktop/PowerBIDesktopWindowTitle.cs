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
    // PowerBIDesktopWindowTitleTests checks this list against the resources of an installed Power BI Desktop.
    private static readonly ImmutableArray<string> s_suffixes =
    [
        " - Power BI Desktop",
        " – Power BI Desktop", // en dash
        " — Power BI Desktop", // em dash
        "–Power BI Desktop", // en dash without spaces
        " — Power BI Desktop", // no-break space and em dash
    ];

    // Only the last suffix in the title is removed, so a report name that contains a suffix keeps it. A title that
    // is a report name alone, ending with a suffix, cannot be told apart from a title with the suffix.
    /// <summary>
    /// Returns the name of the report in <paramref name="windowTitle"/>: the title without the product name that
    /// can follow the name. Returns <see langword="null"/> if the title is <see langword="null"/>, empty or
    /// white space.
    /// </summary>
    public static string? GetReportName(string? windowTitle)
    {
        if (string.IsNullOrWhiteSpace(windowTitle))
        {
            return null;
        }

        var title = windowTitle.Trim();
        foreach (var suffix in s_suffixes)
        {
            var index = title.LastIndexOf(suffix, StringComparison.Ordinal);
            if (index > 0 && IsEndOfTitle(title.AsSpan(index + suffix.Length)))
            {
                return title[..index];
            }
        }

        return title;
    }

    // The edition for Power BI Report Server appends its release to the product name, as in
    // "Power BI Desktop (September 2025)":
    // https://learn.microsoft.com/power-bi/report-server/install-powerbi-desktop#verify-youre-using-the-correct-version
    private static bool IsEndOfTitle(ReadOnlySpan<char> afterSuffix)
    {
        return afterSuffix.IsEmpty || (afterSuffix.StartsWith(" (", StringComparison.Ordinal) && afterSuffix.EndsWith(')'));
    }
}
