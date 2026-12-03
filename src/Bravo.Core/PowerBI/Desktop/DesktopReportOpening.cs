using System;
using System.Collections.Generic;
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
    /// <see cref="DesktopReportConnectionMode.UnsupportedDatabaseCollectionEmpty"/>. A failure to list the reports
    /// while Power BI Desktop loads the file does not end the wait.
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
    /// <see cref="ErrorCode.DesktopReportsListFailed"/>: the reports could not be listed before the file was opened.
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
        var candidates = new HashSet<int>();
        DesktopReport? previous = null;
        BravoException? listFailure = null;
        while (_time.GetElapsedTime(start) < s_waitLimit)
        {
            await Task.Delay(s_pollInterval, _time, cancellationToken).ConfigureAwait(false);

            IReadOnlyList<DesktopReport> reports;
            try
            {
                reports = _source.GetReports();
            }
            catch (BravoException exception) when (exception.Code == ErrorCode.DesktopReportsListFailed)
            {
                // Power BI Desktop goes on loading the file: the list is read again at the next poll.
                listFailure = exception;
                continue;
            }

            listFailure = null;
            var started = reports.Where(report => !running.Contains(report.ProcessId)).ToList();
            var report = started.Find(report => IsLoaded(report, fileName));
            if (report is not null && IsConfirmed(report, previous))
            {
                return report;
            }

            previous = report;
            if (UpdateCandidates(candidates, started, fileName) && candidates.Count == 0)
            {
                // No error: closing Power BI Desktop while it loads the file is how the user stops opening it. A
                // crash of Power BI Desktop, or another instance that closes before it shows a title, cannot be told
                // apart, and ends the same way.
                return null;
            }
        }

        // A list that could not be read since the last failure is the likely reason why no report was seen.
        throw new BravoException(
            ErrorCode.DesktopReportOpenTimedOut, "Power BI Desktop did not show the report in time.", listFailure);
    }

    private static bool IsLoaded(DesktopReport report, string fileName)
    {
        // The title of the window names the file once Power BI Desktop has loaded it. A report whose engine has not
        // started, does not listen yet, or does not answer yet, as an engine that is busy loading a large model, is
        // still waited for, so that the report returned has the connection mode of the loaded file.
        if (!IsOfFile(report, fileName))
        {
            return false;
        }

        return report.ConnectionMode is not (DesktopReportConnectionMode.UnsupportedAnalysisServicesProcessNotFound
            or DesktopReportConnectionMode.UnsupportedAnalysisServicesConnectionNotFound
            or DesktopReportConnectionMode.UnsupportedConnectionException);
    }

    private static bool IsConfirmed(DesktopReport report, DesktopReport? previous)
    {
        // A supported report holds the model of the file. Any other mode, such as an engine with no database, is
        // also what an engine shows before it has attached the model: such a report is returned only when the
        // previous read gave the same report, as for a report with a live connection.
        return report.ConnectionMode == DesktopReportConnectionMode.Supported || report == previous;
    }

    /// <summary>
    /// Updates <paramref name="candidates"/>, the processes started after the file was opened that can still show
    /// its report, and returns whether one of them has closed since the previous read.
    /// </summary>
    private static bool UpdateCandidates(HashSet<int> candidates, List<DesktopReport> started, string fileName)
    {
        // A process can show the report of the file while it has no title yet, or the title of the file. One with
        // another title, such as a blank report that the user opened meanwhile, cannot, and its closing does not
        // end the wait.
        foreach (var report in started)
        {
            if (report.Name is null || IsOfFile(report, fileName))
            {
                candidates.Add(report.ProcessId);
            }
            else
            {
                candidates.Remove(report.ProcessId);
            }
        }

        var startedIds = started.Select(report => report.ProcessId).ToHashSet();
        return candidates.RemoveWhere(processId => !startedIds.Contains(processId)) > 0;
    }

    private static bool IsOfFile(DesktopReport report, string fileName)
    {
        if (report.Name is not { } name)
        {
            return false;
        }

        // The case is ignored, as Windows ignores it in a file name: a path that the caller gives may not have the
        // case of the name on disk. Power BI Desktop follows the name with a marker in square brackets for a file
        // that it opened read-only, such as "Sales [Read-Only]". A name that only begins with the file name, such as
        // "Sales Q1" for Sales.pbix, is the one of another file.
        return name.Equals(fileName, StringComparison.OrdinalIgnoreCase)
            || name.StartsWith(fileName + " [", StringComparison.OrdinalIgnoreCase);
    }
}
