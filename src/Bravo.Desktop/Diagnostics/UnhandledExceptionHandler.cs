using System;
using System.Diagnostics;
using System.IO;
using System.Threading;
using System.Threading.Tasks;
using System.Windows.Forms;
using Bravo.Core.Telemetry;
using Bravo.Desktop.Logging;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;

namespace Bravo.Desktop.Diagnostics;

/// <summary>
/// Handles the exceptions that no code catches: it logs the crash, sends it as telemetry, and shows a dialog.
/// The runtime then ends the process.
/// </summary>
/// <remarks>
/// <para>
/// <c>Main</c> installs the handler first, and attaches the services of the application once they're built. A
/// crash before that is only shown in the dialog.
/// </para>
/// <para>
/// The handler also logs, and sends as telemetry, the exception of a task that faulted and that nothing
/// observed. The application keeps running.
/// </para>
/// </remarks>
internal sealed partial class UnhandledExceptionHandler
{
    private readonly TimeProvider _timeProvider;
    private readonly Action<Exception, DateTimeOffset, string, string?> _showDialog;
    private readonly Action _waitForProcessExit;
    private volatile Attachment? _attachment;
    private int _handlingThreadId;

    /// <param name="timeProvider">Provides the time of a crash.</param>
    /// <param name="showDialog">
    /// Shows the dialog for an exception, with the time and the trace ID of the crash and the name of the log
    /// file, if any, until the user closes it.
    /// </param>
    /// <param name="waitForProcessExit">Blocks a thread until the runtime ends the process.</param>
    internal UnhandledExceptionHandler(
        TimeProvider timeProvider,
        Action<Exception, DateTimeOffset, string, string?> showDialog,
        Action waitForProcessExit)
    {
        _timeProvider = timeProvider;
        _showDialog = showDialog;
        _waitForProcessExit = waitForProcessExit;
    }

    /// <summary>
    /// Creates a handler and subscribes it to the unhandled exceptions of the process.
    /// </summary>
    /// <remarks>
    /// Call this method before the first window is created.
    /// </remarks>
    public static UnhandledExceptionHandler Install()
    {
        var handler = new UnhandledExceptionHandler(
            TimeProvider.System,
            static (exception, time, traceId, logFileName) => UnhandledExceptionDialog.Show(exception, time, traceId, logFileName),
            static () => Thread.Sleep(Timeout.Infinite));

        // By default, Windows Forms catches an exception thrown on the UI thread and shows a dialog box that lets
        // the user continue. Rethrow it instead, so that it reaches this handler as any other unhandled exception
        // does. The mode must be set before the first window is created.
        // https://learn.microsoft.com/dotnet/api/system.windows.forms.application.setunhandledexceptionmode
        Application.SetUnhandledExceptionMode(UnhandledExceptionMode.ThrowException, threadScope: false);
        AppDomain.CurrentDomain.UnhandledException += handler.OnUnhandledException;
        TaskScheduler.UnobservedTaskException += handler.OnUnobservedTaskException;

        return handler;
    }

    /// <summary>
    /// Attaches the services of the application: the logger, the log file, which the dialog names, and the
    /// telemetry client.
    /// </summary>
    /// <remarks>
    /// The handler keeps working after the services are disposed, because a thread can crash while
    /// <c>Main</c> returns. It then still shows the dialog.
    /// </remarks>
    public void Attach(IServiceProvider services)
    {
        ArgumentNullException.ThrowIfNull(services);

        // Resolving the telemetry client reads the policies, which can fail, so it's resolved only when an
        // exception is sent.
        Attach(
            services.GetRequiredService<ILogger<UnhandledExceptionHandler>>(),
            services.GetRequiredService<FileLoggerProvider>().LogFilePath,
            services.GetRequiredService<ITelemetryClient>);
    }

    internal void Attach(ILogger logger, string? logFilePath, Func<ITelemetryClient> getTelemetryClient)
    {
        _attachment = new Attachment(logger, logFilePath, getTelemetryClient);
    }

    // The runtime raises the event on the thread whose exception is unhandled, and ends the process as soon as a
    // handler returns on any thread. Only the first crash is handled: an exception on another thread waits here
    // for the process to end, and an exception on the same thread is ignored. A failure of the handler itself is
    // ignored too, and the runtime ends the process for the original exception.
    // https://learn.microsoft.com/dotnet/api/system.appdomain.unhandledexception
    internal void OnUnhandledException(object? sender, UnhandledExceptionEventArgs e)
    {
        var threadId = Environment.CurrentManagedThreadId;
        var handlingThreadId = Interlocked.CompareExchange(ref _handlingThreadId, threadId, 0);
        if (handlingThreadId == threadId)
        {
            return;
        }

        if (handlingThreadId != 0)
        {
            _waitForProcessExit();

            return;
        }

        try
        {
            // A language other than C# can throw an object that isn't an exception.
            var exception = e.ExceptionObject as Exception
                ?? new InvalidOperationException($"An object that is not an exception was thrown: {e.ExceptionObject}.");
            HandleCrash(exception);
        }
        catch (Exception)
        {
            // Nothing is left to report the failure with.
        }
    }

    // The runtime raises the event on the finalizer thread, when it collects a task whose exception nothing
    // observed, and then continues. The handler doesn't mark the exception as observed, which makes no difference
    // to the runtime by default. Logging the exception and getting its details read the debug symbols, so both
    // run on a thread pool thread rather than block the finalizer thread.
    // https://learn.microsoft.com/dotnet/standard/asynchronous-programming-patterns/task-exception-handling
    internal void OnUnobservedTaskException(object? sender, UnobservedTaskExceptionEventArgs e)
    {
        if (_attachment is not { } attachment)
        {
            return;
        }

        var exception = e.Exception;
        _ = ThreadPool.QueueUserWorkItem(_ =>
        {
            Try(() => Log.TaskExceptionUnobserved(attachment.Logger, exception));
            Try(() => attachment.GetTelemetryClient().TrackException(exception));
        });
    }

    // Runs a step that must not stop the next one. A logger provider can throw to the code that logs, resolving
    // the telemetry client can fail because the policies can't be read, and the services can be disposed.
    private static void Try(Action step)
    {
        try
        {
            step();
        }
        catch (Exception)
        {
            // The next step still runs.
        }
    }

    private void HandleCrash(Exception exception)
    {
        var time = _timeProvider.GetUtcNow();
        var attachment = _attachment;

        // The crash record, the telemetry item, and the dialog have the same trace ID, so the dialog finds the
        // crash in the log file. An exception that leaves a request keeps the trace ID of the request. The log
        // file writes only W3C trace IDs, so a current activity of another ID format gets a new activity too.
        using var activity = Activity.Current is { IdFormat: ActivityIdFormat.W3C }
            ? null
            : new Activity("Bravo.Crash").SetIdFormat(ActivityIdFormat.W3C).Start();
        var traceId = Activity.Current!.TraceId.ToHexString();

        if (attachment is not null)
        {
            Try(() => Log.Crashed(attachment.Logger, exception));
            Try(() => attachment.GetTelemetryClient().TrackUnhandledException(exception));
        }

        _showDialog(exception, time, traceId, Path.GetFileName(attachment?.LogFilePath));
    }

    private sealed record Attachment(ILogger Logger, string? LogFilePath, Func<ITelemetryClient> GetTelemetryClient);

    private static partial class Log
    {
        [LoggerMessage(
            EventId = 1,
            Level = LogLevel.Critical,
            Message = "Bravo is ending because of an unhandled exception.")]
        public static partial void Crashed(ILogger logger, Exception exception);

        [LoggerMessage(
            EventId = 3,
            Level = LogLevel.Error,
            Message = "A task faulted, and its exception was never observed.")]
        public static partial void TaskExceptionUnobserved(ILogger logger, Exception exception);
    }
}
