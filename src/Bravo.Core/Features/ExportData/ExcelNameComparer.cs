using System;
using System.Collections.Generic;

namespace Bravo.Core.Features.ExportData;

/// <summary>
/// Compares the names of two sheets, which must be different for both Excel and the library that writes the workbook.
/// The library uses the invariant culture and ignores case. Excel also takes some letters for two others, such as "ß"
/// for "ss", and refuses to open a workbook if two of its sheets have the same name in this sense.
/// </summary>
internal sealed class ExcelNameComparer : IEqualityComparer<string>
{
    public bool Equals(string? x, string? y)
    {
        return StringComparer.InvariantCultureIgnoreCase.Equals(Expand(x), Expand(y));
    }

    public int GetHashCode(string name)
    {
        return StringComparer.InvariantCultureIgnoreCase.GetHashCode(Expand(name)!);
    }

    private static string? Expand(string? name)
    {
        return name?.ToLowerInvariant()
            .Replace("ß", "ss", StringComparison.Ordinal)
            .Replace("æ", "ae", StringComparison.Ordinal)
            .Replace("œ", "oe", StringComparison.Ordinal)
            .Replace("þ", "th", StringComparison.Ordinal);
    }
}
