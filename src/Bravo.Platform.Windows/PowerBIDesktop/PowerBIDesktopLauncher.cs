using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Bravo.Core.Errors;
using Bravo.Core.PowerBIDesktop;

namespace Bravo.Platform.Windows.PowerBIDesktop;

/// <summary>
/// Opens Power BI Desktop files through the Windows shell, and waits for Power BI Desktop to show their reports.
/// </summary>
public sealed class PowerBIDesktopLauncher : IPowerBIDesktopLauncher
{
    private static readonly TimeSpan s_pollInterval = TimeSpan.FromSeconds(1);

    // Loading a large model can take minutes. In https://github.com/sql-bi/Bravo/issues/514 a file took about four
    // and a half minutes to load.
    private static readonly TimeSpan s_timeout = TimeSpan.FromMinutes(5);

    private readonly IPowerBIDesktopReportSource _reportSource;
    private readonly TimeProvider _timeProvider;
    private readonly Action<string> _startFile;

    public PowerBIDesktopLauncher(IPowerBIDesktopReportSource reportSource, TimeProvider timeProvider)
        : this(reportSource, timeProvider, StartFile)
    {
    }

    // Tests pass a function that stands in for the Windows shell, so that no test opens a file with its program.
    internal PowerBIDesktopLauncher(IPowerBIDesktopReportSource reportSource, TimeProvider timeProvider, Action<string> startFile)
    {
        _reportSource = reportSource;
        _timeProvider = timeProvider;
        _startFile = startFile;
    }

    public async Task<PowerBIDesktopReport?> OpenFileAsync(string path, CancellationToken cancellationToken)
    {
        // The shell opens whatever a path specifies, including a program, so check the path here too, whatever the
        // caller has checked.
        if (!PowerBIDesktopFile.IsValidPath(path))
        {
            throw new ArgumentException("The path isn't the fully qualified path of a .pbix file.", nameof(path));
        }

        // File.Exists also returns false for a directory, such as one named Sales.pbix, which the shell would open
        // in File Explorer.
        if (!File.Exists(path))
        {
            throw new BravoException(ErrorCode.DesktopReportOpenFailed, "The file doesn't exist.");
        }

        // Power BI Desktop opens each file in a separate process, and the shell doesn't always return that process
        // (https://learn.microsoft.com/windows/win32/api/shellapi/ns-shellapi-shellexecuteinfow, hProcess). So the
        // file's report belongs to an instance that wasn't running before the file was opened.
        var runningProcessIds = _reportSource.GetReports().Select(report => report.ProcessId).ToHashSet();

        cancellationToken.ThrowIfCancellationRequested();
        try
        {
            _startFile(path);
        }
        catch (Win32Exception exception)
        {
            throw new BravoException(ErrorCode.DesktopReportOpenFailed, "Windows couldn't start the program that opens the file.", exception);
        }

        var fileName = Path.GetFileNameWithoutExtension(path);
        var candidates = new HashSet<int>();
        PowerBIDesktopReport? previous = null;
        BravoException? listFailure = null;
        var start = _timeProvider.GetTimestamp();
        while (_timeProvider.GetElapsedTime(start) < s_timeout)
        {
            await Task.Delay(s_pollInterval, _timeProvider, cancellationToken).ConfigureAwait(false);

            IReadOnlyList<PowerBIDesktopReport> reports;
            try
            {
                reports = _reportSource.GetReports();
                listFailure = null;
            }
            catch (BravoException exception) when (exception.Code == ErrorCode.DesktopReportsListFailed)
            {
                // Power BI Desktop goes on loading the file, so read the list again at the next poll. That read
                // doesn't confirm a report from the read before the failure, because the two reads aren't consecutive.
                listFailure = exception;
                previous = null;
                continue;
            }

            var started = reports.Where(report => !runningProcessIds.Contains(report.ProcessId)).ToList();
            var fileReport = started.Find(report => IsOfFile(report, fileName) && !IsLoading(report));

            // A supported report holds the file's model. Any other mode, such as
            // UnsupportedDatabaseCollectionEmpty, is also what an instance reports before it attaches the model, so
            // return the report only when two consecutive reads agree. A report with a live connection stays in that
            // mode.
            if (fileReport is not null && (fileReport.ConnectionMode == DesktopReportConnectionMode.Supported || fileReport == previous))
            {
                return fileReport;
            }

            previous = fileReport;
            if (HasLastCandidateClosed(candidates, started, fileName))
            {
                // Closing Power BI Desktop while it loads the file is how the user stops opening it, so this isn't an
                // error. A crash of Power BI Desktop can't be told apart, and it ends the same way.
                return null;
            }
        }

        // A list that failed since the last successful read is the likely reason why no report was seen.
        throw new BravoException(ErrorCode.DesktopReportOpenTimedOut, "Power BI Desktop didn't show the report in time.", listFailure);
    }

    private static void StartFile(string path)
    {
        Process.Start(new ProcessStartInfo(path) { UseShellExecute = true })?.Dispose();
    }

    private static bool IsOfFile(PowerBIDesktopReport report, string fileName)
    {
        // Ignore case, as Windows does for file names, because the path that the caller specifies might not have the
        // case of the name on disk. For a file that it opened read-only, Power BI Desktop appends a marker in square
        // brackets to the name, such as "Sales [Read-Only]". A name that only begins with the file name, such as
        // "Sales Q1" for Sales.pbix, belongs to another file.
        return report.Name is { } name
            && (name.Equals(fileName, StringComparison.OrdinalIgnoreCase)
                || name.StartsWith(fileName + " [", StringComparison.OrdinalIgnoreCase));
    }

    private static bool IsLoading(PowerBIDesktopReport report)
    {
        // An Analysis Services instance that hasn't started, doesn't listen, or doesn't respond yet, for example
        // because it's loading a large model.
        return report.ConnectionMode is DesktopReportConnectionMode.UnsupportedAnalysisServicesProcessNotFound
            or DesktopReportConnectionMode.UnsupportedAnalysisServicesConnectionNotFound
            or DesktopReportConnectionMode.UnsupportedConnectionException;
    }

    /// <summary>
    /// Updates the candidates, which are the instances started after the file was opened that can still show its
    /// report, and returns whether the last of them has closed.
    /// </summary>
    private static bool HasLastCandidateClosed(HashSet<int> candidates, List<PowerBIDesktopReport> started, string fileName)
    {
        // An instance can still show the file's report while it has no title or has the file's title. An instance
        // with another title, such as a blank report that the user opened meanwhile, can't, and closing it doesn't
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

        var startedProcessIds = started.Select(report => report.ProcessId).ToHashSet();
        var closed = candidates.RemoveWhere(processId => !startedProcessIds.Contains(processId));

        return closed > 0 && candidates.Count == 0;
    }
}
