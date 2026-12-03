using System;
using System.IO;

namespace Bravo.Core.PowerBI.Desktop;

/// <summary>
/// The rule for the path of a Power BI Desktop file that the application asks Windows to open.
/// </summary>
public static class DesktopFilePath
{
    /// <summary>
    /// The extension of a Power BI Desktop file, <c>.pbix</c>.
    /// </summary>
    public const string Extension = ".pbix";

    /// <summary>
    /// Returns whether <paramref name="path"/> is a fully qualified path, such as <c>C:\Reports\Sales.pbix</c>,
    /// whose extension is <c>.pbix</c> in any case.
    /// </summary>
    /// <remarks>
    /// Whether the file exists is not checked.
    /// </remarks>
    public static bool IsValid(string path)
    {
        ArgumentNullException.ThrowIfNull(path);

        // A relative path would be resolved against the current directory of the host, which the caller does not
        // know.
        if (!Path.IsPathFullyQualified(path))
        {
            return false;
        }

        return Path.GetExtension(path).Equals(Extension, StringComparison.OrdinalIgnoreCase);
    }
}
