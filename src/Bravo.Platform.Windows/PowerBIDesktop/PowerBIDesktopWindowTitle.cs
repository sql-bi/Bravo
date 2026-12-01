using System;
using System.Globalization;

namespace Bravo.Platform.Windows.PowerBIDesktop;

/// <summary>
/// The title of the main window of Power BI Desktop.
/// </summary>
public static class PowerBIDesktopWindowTitle
{
    private const string ProductName = "Power BI Desktop";

    // Power BI Desktop documents no format for the title. It has been seen in two forms: the name of the report
    // alone, and the name followed by a dash and the product name, as in "Sales - Power BI Desktop". The dash and
    // the spaces around it change with the language of Power BI Desktop: a hyphen, an en dash or an em dash, with
    // a space, a no-break space or nothing before it. The product name is the same in every language.
    //
    // The suffix is removed only at the end of the title, so a report whose name contains the product name keeps
    // it. One case cannot be told apart: a title that is the name alone, of a report whose name itself ends with
    // a dash and the product name.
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
        if (!title.EndsWith(ProductName, StringComparison.Ordinal))
        {
            return title;
        }

        var beforeProductName = title.AsSpan(0, title.Length - ProductName.Length).TrimEnd();
        if (beforeProductName.IsEmpty || !IsDash(beforeProductName[^1]))
        {
            return title;
        }

        var name = beforeProductName[..^1].TrimEnd();
        if (name.IsEmpty)
        {
            return title;
        }

        return name.ToString();
    }

    // The minus sign (U+2212) is a mathematical symbol for Unicode, not dash punctuation.
    private static bool IsDash(char character)
    {
        return char.GetUnicodeCategory(character) == UnicodeCategory.DashPunctuation || character == '−';
    }
}
