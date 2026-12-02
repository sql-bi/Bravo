using System;
using System.Diagnostics;
using System.IO;
using Bravo.Desktop.Development;
using Bravo.Desktop.Telemetry;
using Microsoft.Extensions.Logging;

namespace Bravo.Desktop.Diagnostics;

/// <summary>
/// Handles an unhandled exception in the process that crashes.
/// </summary>
/// <remarks>
/// It writes a crash report file to the log folder, logs a critical record with the same trace ID, and starts the
/// crash reporter: a second process of the same executable, which shows the report. If the data folder is not
/// known yet, the report cannot be written, or the reporter does not start, it shows a message box in this process
/// instead.
/// </remarks>
internal sealed partial class CrashReporting : IFatalExceptionHandler
{
    private readonly TimeProvider _timeProvider;
    private readonly ICrashReporterLauncher _reporter;
    private readonly Action<Exception, string?> _tellUser;
    private readonly Func<PersonalNames> _personalNames;

    // Written on the main thread, read on the thread where the exception was unhandled.
    private volatile ReportDestination? _destination;
    private volatile AttachedLog? _log;

    /// <summary>
    /// <paramref name="tellUser"/> shows the exception to the user in this process; its second argument is the
    /// path of the crash report, or <see langword="null"/> if none was written.
    /// </summary>
    /// <remarks>
    /// <paramref name="personalNames"/> is called only when a crash occurs, so that a normal start does not ask
    /// Windows for the names of the user and of the computer.
    /// </remarks>
    public CrashReporting(
        TimeProvider timeProvider,
        ICrashReporterLauncher reporter,
        Action<Exception, string?> tellUser,
        Func<PersonalNames> personalNames)
    {
        _timeProvider = timeProvider;
        _reporter = reporter;
        _tellUser = tellUser;
        _personalNames = personalNames;
    }

    /// <summary>
    /// Enables crash reports: from this call on, a crash writes a report to the log folder of
    /// <paramref name="dataFolder"/>.
    /// </summary>
    /// <remarks>
    /// The report gets <paramref name="version"/> and the ID of <paramref name="session"/>, the telemetry session
    /// of the run. <paramref name="development"/> holds the development options that are passed on to the crash
    /// reporter.
    /// </remarks>
    public void WriteReportsIn(
        DataFolder dataFolder,
        string version,
        TelemetrySession session,
        DevelopmentOptions development)
    {
        ArgumentNullException.ThrowIfNull(dataFolder);
        ArgumentNullException.ThrowIfNull(session);
        ArgumentNullException.ThrowIfNull(development);

        _destination = new ReportDestination(HostLog.GetFolder(dataFolder), version, session, development);
    }

    /// <summary>
    /// Attaches the log: from this call on, a crash is logged as a critical record, and its report contains the
    /// name of the log file.
    /// </summary>
    /// <remarks>
    /// Dispose the returned object to detach the log, before the log itself is disposed.
    /// </remarks>
    public IDisposable AttachLog(HostLog log)
    {
        ArgumentNullException.ThrowIfNull(log);

        _log = new AttachedLog(log.Factory.CreateLogger<CrashReporting>(), log.FilePath);
        return new Detachment(this);
    }

    public void Handle(Exception exception)
    {
        // The log record and the crash report get the same trace ID: the one of the current Activity, if the
        // exception was unhandled inside one, otherwise the one of an Activity started here.
        using var crashActivity = Activity.Current is null ? new Activity("Bravo.Crash").Start() : null;
        var trace = HostLogger.GetTraceId(Activity.Current);

        var log = _log;
        var destination = _destination;
        var reportPath = destination is null ? null : WriteReport(exception, trace, destination, log);
        if (log is not null)
        {
            LogCrashed(log.Logger, exception, reportPath ?? "none");
        }

        // This process deliberately sends no telemetry for the crash, not even when the report is not written or
        // the reporter does not start: the reporter sends it (CrashReportSubmission).
        if (reportPath is null || destination is null || !_reporter.TryStart(reportPath, destination.Development))
        {
            _tellUser(exception, reportPath);
        }
    }

    private string? WriteReport(Exception exception, string? trace, ReportDestination destination, AttachedLog? log)
    {
        // Catch every exception: whatever fails while the report is created or written, the crash must still be
        // logged and shown to the user.
        try
        {
            var time = _timeProvider.GetUtcNow();
            var logFile = log?.FilePath;
            var report = CrashReport.Create(
                exception, destination.Version, destination.Session, time, trace, Path.GetFileName(logFile), _personalNames());
            var name = CrashReportFile.GetName(logFile, time, Environment.ProcessId);
            return CrashReportFile.Write(destination.Folder, name, report);
        }
        catch (Exception failure)
        {
            if (log is not null)
            {
                LogReportNotWritten(log.Logger, failure, destination.Folder);
            }

            return null;
        }
    }

    private sealed record ReportDestination(
        string Folder,
        string Version,
        TelemetrySession Session,
        DevelopmentOptions Development);

    private sealed record AttachedLog(ILogger Logger, string? FilePath);

    private sealed class Detachment(CrashReporting reporting) : IDisposable
    {
        private readonly CrashReporting _reporting = reporting;

        public void Dispose()
        {
            _reporting._log = null;
        }
    }
}
