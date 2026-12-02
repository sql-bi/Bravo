using System;
using Bravo.Desktop.Telemetry;

namespace Bravo.Desktop.Diagnostics;

// The report deliberately has no command line, environment variable, setting, credential or memory dump, and
// PersonalNames removes the names of the user and of the computer from its texts. The crash dialog tells the user
// that the report holds no name of the user or of the computer, and the user may attach the report to a public
// GitHub issue.
/// <summary>
/// The content of a crash report file, for the user and for support: the version of the build, the time of the
/// crash, the telemetry session of the run, the trace ID of the crash in the log, the name of the log file, and
/// the exception with its inner exceptions and their stack traces.
/// </summary>
internal sealed record CrashReport
{
    // Increase the value for a change that would make a reader of the earlier format misread a report.
    /// <summary>
    /// The format version of the reports that this build writes.
    /// </summary>
    public const int CurrentFormat = 2;

    public int Format { get; init; } = CurrentFormat;

    /// <summary>
    /// The version of the build that crashed, in the form that is shown to the user.
    /// </summary>
    public required string Version { get; init; }

    public required DateTimeOffset Time { get; init; }

    /// <summary>
    /// The ID of the telemetry session of the run that crashed, or <see langword="null"/> in a report of format 1.
    /// </summary>
    public string? Session { get; init; }

    /// <summary>
    /// The trace ID of the log record of the crash, or <see langword="null"/> if the crash had none.
    /// </summary>
    public string? Trace { get; init; }

    /// <summary>
    /// The file name of the log file of the run, which is in the same folder as the report, or
    /// <see langword="null"/> if the run had no log file.
    /// </summary>
    public string? LogFile { get; init; }

    public required CrashReportError Exception { get; init; }

    /// <summary>
    /// Creates the report of <paramref name="exception"/>.
    /// </summary>
    /// <remarks>
    /// <paramref name="personalNames"/> removes the names of the user and of the computer from the texts of the
    /// exception: an exception message can contain a path or a user name.
    /// </remarks>
    public static CrashReport Create(
        Exception exception,
        string version,
        TelemetrySession session,
        DateTimeOffset time,
        string? trace,
        string? logFile,
        PersonalNames personalNames)
    {
        ArgumentNullException.ThrowIfNull(exception);
        ArgumentNullException.ThrowIfNull(session);
        ArgumentNullException.ThrowIfNull(personalNames);

        return new CrashReport
        {
            Version = version,
            Time = time,
            Session = session.Id,
            Trace = trace,
            LogFile = logFile,
            Exception = new CrashReportError
            {
                Type = exception.GetType().FullName ?? exception.GetType().Name,
                Message = personalNames.RemoveFrom(exception.Message),

                // Exception.ToString(), which includes the inner exceptions and the stack traces, split into lines:
                // the JSON file then has one line for each line of that text.
                Text = personalNames.RemoveFrom(exception.ToString()).ReplaceLineEndings("\n").Split('\n'),
                Chain = ExceptionChain.Create(exception, personalNames),
            },
        };
    }
}
