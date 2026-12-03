using System;
using System.IO;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Bravo.Core.Errors;

namespace Bravo.Core.PowerBI.Desktop;

/// <summary>
/// Opens a Power BI Desktop file and waits until Power BI Desktop shows its report.
/// </summary>
public sealed class DesktopReportOpening(IDesktopReportSource source, IDesktopFileLauncher launcher, TimeProvider time)
{
    // How often the list of the reports is read while Power BI Desktop loads the file: the report is returned at
    // most this long after it is ready.
    private static readonly TimeSpan s_pollInterval = TimeSpan.FromSeconds(1);

    // Loading a large model can take minutes: in https://github.com/sql-bi/Bravo/issues/514 a file took about four
    // and a half minutes to load.
    private static readonly TimeSpan s_waitLimit = TimeSpan.FromMinutes(5);

    private readonly IDesktopReportSource _source = source;
    private readonly IDesktopFileLauncher _launcher = launcher;
    private readonly TimeProvider _time = time;

    /// <summary>
    /// Opens the file at <paramref name="path"/> in Power BI Desktop, and returns its report once Power BI Desktop
    /// has loaded the file.
    /// </summary>
    /// <remarks>
    /// The report has the connection mode that it has once loaded: for a report with a live connection, it is
    /// <see cref="DesktopReportConnectionMode.UnsupportedDatabaseCollectionEmpty"/>.
    /// </remarks>
    /// <returns>
    /// The report, or <see langword="null"/> if Power BI Desktop closed before it showed the report, as when the
    /// user closed it while it loaded the file.
    /// </returns>
    /// <param name="path">A path that <see cref="DesktopFilePath.IsValid"/> accepts.</param>
    /// <param name="cancellationToken">
    /// Stops the wait, not Power BI Desktop, which goes on opening the file.
    /// </param>
    /// <exception cref="BravoException">
    /// <see cref="ErrorCode.DesktopReportsListFailed"/>: the reports could not be listed.
    /// <see cref="ErrorCode.DesktopReportOpenFailed"/>: the file does not exist, or Windows could not start the
    /// program that opens it.
    /// <see cref="ErrorCode.DesktopReportOpenTimedOut"/>: Power BI Desktop did not show the report within five
    /// minutes.
    /// </exception>
    public async Task<DesktopReport?> OpenAsync(string path, CancellationToken cancellationToken)
    {
        // The process that the shell starts is not used: ShellExecuteEx does not always give one
        // (https://learn.microsoft.com/windows/win32/api/shellapi/ns-shellapi-shellexecuteinfow, hProcess). Power
        // BI Desktop opens each file in a process of its own, so the report of the file is the one of an instance
        // that was not running before.
        var running = _source.GetReports().Select(report => report.ProcessId).ToHashSet();

        _launcher.Open(path);

        var fileName = Path.GetFileNameWithoutExtension(path);
        var start = _time.GetTimestamp();
        var instanceStarted = false;
        while (true)
        {
            await Task.Delay(s_pollInterval, _time, cancellationToken).ConfigureAwait(false);

            var started = _source.GetReports().Where(report => !running.Contains(report.ProcessId)).ToList();
            var loaded = started.Find(report => IsLoaded(report, fileName));
            if (loaded is not null)
            {
                return loaded;
            }

            if (started.Count > 0)
            {
                instanceStarted = true;
            }
            else if (instanceStarted)
            {
                // No error: closing Power BI Desktop while it loads the file is how the user stops opening it. A
                // crash of Power BI Desktop cannot be told apart, and ends the same way.
                return null;
            }

            if (_time.GetElapsedTime(start) >= s_waitLimit)
            {
                throw new BravoException(ErrorCode.DesktopReportOpenTimedOut, "Power BI Desktop did not show the report in time.");
            }
        }
    }

    private static bool IsLoaded(DesktopReport report, string fileName)
    {
        // The title of the window names the file once Power BI Desktop has loaded it. A report whose engine has not
        // started, or does not listen yet, is still waited for, so that the report returned has the connection mode
        // of the loaded file.
        if (!IsOfFile(report, fileName))
        {
            return false;
        }

        return report.ConnectionMode is not (DesktopReportConnectionMode.UnsupportedAnalysisServicesProcessNotFound
            or DesktopReportConnectionMode.UnsupportedAnalysisServicesConnectionNotFound);
    }

    private static bool IsOfFile(DesktopReport report, string fileName)
    {
        if (report.Name is not { } name)
        {
            return false;
        }

        // The case is ignored, as Windows ignores it in a file name: a path that the caller gives may not have the
        // case of the name on disk. Power BI Desktop can follow the name with a marker, as for a file that it
        // opened read-only.
        return name.Equals(fileName, StringComparison.OrdinalIgnoreCase)
            || name.StartsWith(fileName + " ", StringComparison.OrdinalIgnoreCase);
    }
}
