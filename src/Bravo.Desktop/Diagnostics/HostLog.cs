using System;
using System.IO;
using Bravo.Api.Diagnostics;
using Bravo.Platform.Windows.Diagnostics;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.EventLog;

namespace Bravo.Desktop.Diagnostics;

/// <summary>
/// The log of the process.
/// </summary>
/// <remarks>
/// <c>Program.Main</c> opens it after the single-instance arbitration, before any other code of the application
/// logs, and disposes it after the host. Every record goes to the in-memory buffer that the diagnostics pane reads
/// and to the log file of the run. Warnings and errors also go to the Windows Event Log, if the log was opened
/// with <c>writeToEventLog</c>.
/// </remarks>
internal sealed partial class HostLog : IDisposable
{
    /// <summary>
    /// The name of the log folder inside the data folder.
    /// </summary>
    public const string FolderName = "Logs";

    /// <summary>
    /// Returns the log folder of <paramref name="dataFolder"/>.
    /// </summary>
    /// <remarks>
    /// The crash reports are written to the same folder.
    /// </remarks>
    public static string GetFolder(DataFolder dataFolder)
    {
        ArgumentNullException.ThrowIfNull(dataFolder);

        return Path.Combine(dataFolder.Path, FolderName);
    }

    // The categories of libraries are logged from Warning: at Information, ASP.NET Core and HttpClient log every
    // request with its URL.
    /// <summary>
    /// The prefix of the log categories of the application, which are logged from Information.
    /// </summary>
    private const string ApplicationCategories = "Bravo";

    private readonly LogFile? _file;
    private readonly ILoggerProvider? _eventLog;

    private HostLog(ILoggerFactory factory, LogBuffer buffer, LogFile? file, ILoggerProvider? eventLog)
    {
        Factory = factory;
        Buffer = buffer;
        _file = file;
        _eventLog = eventLog;
    }

    /// <summary>
    /// The logger factory of the process, configured with the providers and the level filters of this log.
    /// </summary>
    public ILoggerFactory Factory { get; }

    /// <summary>
    /// The in-memory buffer of the most recent records, which the diagnostics pane reads through <c>GET /log</c>.
    /// </summary>
    public LogBuffer Buffer { get; }

    /// <summary>
    /// The path of the log file of this run, or <see langword="null"/> if the file could not be created.
    /// </summary>
    public string? FilePath => _file?.Path;

    /// <summary>
    /// Opens the log, with its file in the log folder of <paramref name="dataFolder"/>.
    /// </summary>
    /// <remarks>
    /// If the file cannot be created, the failure is logged as a warning and the log works without a file. With
    /// <paramref name="writeToEventLog"/>, warnings and errors also go to the Windows Event Log. A development
    /// build passes <see langword="false"/>, so that tests on the machine of a developer write nothing there.
    /// </remarks>
    public static HostLog Open(DataFolder dataFolder, bool writeToEventLog, TimeProvider timeProvider)
    {
        ArgumentNullException.ThrowIfNull(dataFolder);
        ArgumentNullException.ThrowIfNull(timeProvider);

        var folder = GetFolder(dataFolder);
        LogFile? file = null;
        Exception? fileFailure = null;
        try
        {
            file = LogFile.Create(folder, timeProvider.GetUtcNow(), Environment.ProcessId);
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
        {
            fileFailure = exception;
        }

        var buffer = new LogBuffer();
        var host = new HostLogProvider(buffer, file, timeProvider);

        // With its default settings the provider writes to the Application log under the event source
        // ".NET Runtime", and gives every entry the event ID 1000. The application registers no event source of
        // its own: that requires administrator rights, which the per-user installation does not have.
        var eventLog = writeToEventLog ? new GuardedLoggerProvider(new EventLogLoggerProvider()) : null;
        var factory = LoggerFactory.Create(builder => Configure(builder, host, eventLog));

        if (fileFailure is not null)
        {
            LogFileUnavailable(factory.CreateLogger<HostLog>(), fileFailure, folder);
        }

        return new HostLog(factory, buffer, file, eventLog);
    }

    public void Dispose()
    {
        // Dispose the factory first, so that no logger writes after the file is closed. The factory does not
        // dispose a provider that was added as an instance, so the Event Log provider is disposed here.
        Factory.Dispose();
        _eventLog?.Dispose();
        _file?.Dispose();
    }

    private static void Configure(ILoggingBuilder builder, ILoggerProvider host, ILoggerProvider? eventLog)
    {
        // These levels are fixed. The diagnostic level of the user settings (DiagnosticLevel) does not change what
        // is logged: it only filters what the diagnostics pane shows. The log file therefore always has the
        // records that support asks for, whatever the user selected.
        builder.SetMinimumLevel(LogLevel.Warning);
        builder.AddFilter(ApplicationCategories, LogLevel.Information);
        builder.AddProvider(host);

        if (eventLog is not null)
        {
            // An Event Log entry has no field for a trace ID. With this option the logger factory adds the trace
            // ID of the current Activity to the scopes of a record, and the Event Log provider writes the scopes
            // into the entry text, before the message.
            builder.Configure(options => options.ActivityTrackingOptions = ActivityTrackingOptions.TraceId);
            builder.AddProvider(eventLog);

            // Only warnings and errors go to the Event Log, which is not intended as a tracing tool
            // (https://learn.microsoft.com/windows/win32/eventlog/logging-guidelines).
            builder.AddFilter<GuardedLoggerProvider>(category: null, LogLevel.Warning);
        }
    }
}
