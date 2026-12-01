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
    // a space, a no-break space or nothing before it. The product name is the same in every language. The edition
    // of Power BI Desktop for Power BI Report Server shows its release in parentheses after the product name, as
    // in "Power BI Desktop (September 2025)":
    // https://learn.microsoft.com/power-bi/report-server/install-powerbi-desktop#verify-youre-using-the-correct-version
    //
    // The suffix is removed only at the end of the title, so a report whose name contains the product name keeps
    // it. One case cannot be told apart: a title that is the name alone, of a report whose name itself ends with
    // a dash and the product name, with or without a part in parentheses.
    /// <summary>
    /// Returns the name of the report in <paramref name="windowTitle"/>: the title without the product name, and
    /// the release of the edition for Power BI Report Server, that can follow the name. Returns
    /// <see langword="null"/> if the title is <see langword="null"/>, empty or white space.
    /// </summary>
    public static string? GetReportName(string? windowTitle)
    {
        if (string.IsNullOrWhiteSpace(windowTitle))
        {
            return null;
        }

        var title = windowTitle.Trim();
        var productNameIndex = title.LastIndexOf(ProductName, StringComparison.Ordinal);
        if (productNameIndex < 0 || !IsEndOfTitle(title.AsSpan(productNameIndex + ProductName.Length)))
        {
            return title;
        }

        var beforeProductName = title.AsSpan(0, productNameIndex).TrimEnd();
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

    // What follows the product name at the end of the title: nothing, or a part in parentheses. Any opening and
    // closing punctuation is accepted, by Unicode category, because the title of that edition in other languages
    // is not documented.
    private static bool IsEndOfTitle(ReadOnlySpan<char> afterProductName)
    {
        var rest = afterProductName.TrimStart();
        if (rest.IsEmpty)
        {
            return true;
        }

        return rest.Length >= 2
            && char.GetUnicodeCategory(rest[0]) == UnicodeCategory.OpenPunctuation
            && char.GetUnicodeCategory(rest[^1]) == UnicodeCategory.ClosePunctuation;
    }

    // The minus sign (U+2212) is a mathematical symbol for Unicode, not dash punctuation.
    private static bool IsDash(char character)
    {
        return char.GetUnicodeCategory(character) == UnicodeCategory.DashPunctuation || character == '−';
    }
}
