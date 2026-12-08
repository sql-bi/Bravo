using System;
using System.IO;

namespace Bravo.Core.PowerBIDesktop;

/// <summary>
/// Defines the Power BI Desktop files that the application opens.
/// </summary>
/// <remarks>
/// The request that asks for a file and the launcher that opens it both check the path, because the Windows shell
/// opens whatever a path specifies, including a program.
/// </remarks>
public static class PowerBIDesktopFile
{
    private const string Extension = ".pbix";

    /// <summary>
    /// Determines whether the specified path is a fully qualified path, such as <c>C:\Reports\Sales.pbix</c>,
    /// with the <c>.pbix</c> extension in any case. It doesn't check whether the file exists.
    /// </summary>
    public static bool IsValidPath(string path)
    {
        ArgumentNullException.ThrowIfNull(path);

        // A relative path would be resolved against the host's current directory, which the caller doesn't know.
        return Path.IsPathFullyQualified(path)
            && Path.GetExtension(path).Equals(Extension, StringComparison.OrdinalIgnoreCase);
    }
}
