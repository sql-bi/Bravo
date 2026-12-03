using System;
using System.ComponentModel;
using System.Diagnostics;
using System.IO;
using Bravo.Core.Errors;
using Bravo.Core.PowerBI.Desktop;

namespace Bravo.Platform.Windows.PowerBI.Desktop;

/// <summary>
/// Opens a Power BI Desktop file with the program that Windows associates with the extension <c>.pbix</c>.
/// </summary>
public sealed class DesktopFileLauncher : IDesktopFileLauncher
{
    public void Open(string path)
    {
        ArgumentNullException.ThrowIfNull(path);

        // With UseShellExecute, Process.Start opens whatever the path names: a program or a script as well as a
        // Power BI Desktop file. The path is therefore checked here too, although
        // POST /power-bi/desktop/reports/open has already validated its request: other code calls this class
        // directly.
        if (!DesktopFilePath.IsValid(path))
        {
            throw new ArgumentException("The path is not the full path of a Power BI Desktop file.", nameof(path));
        }

        // File.Exists is also false for a folder, such as one named Sales.pbix, which the shell would open in File
        // Explorer.
        if (!File.Exists(path))
        {
            throw new BravoException(ErrorCode.DesktopReportOpenFailed, "The file does not exist.");
        }

        var startInfo = new ProcessStartInfo(path) { UseShellExecute = true };
        try
        {
            Process.Start(startInfo)?.Dispose();
        }
        catch (Win32Exception exception)
        {
            throw new BravoException(
                ErrorCode.DesktopReportOpenFailed, "Windows did not start the program that opens the file.", exception);
        }
    }
}
