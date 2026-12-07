using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Threading;
using System.Threading.Tasks;
using Bravo.Api.Tests;
using Bravo.Core.Telemetry;
using Bravo.Desktop.Diagnostics;
using Bravo.Desktop.Logging;
using Bravo.Desktop.Tests.Hosting;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Time.Testing;
using NSubstitute;
using Xunit;

namespace Bravo.Desktop.Tests.Diagnostics;

/// <summary>
/// Tests the handler without installing it. <see cref="UnhandledExceptionHandler.Install"/> would subscribe it
/// to the unhandled exceptions of the test process and set the Windows Forms exception mode of that process.
/// The tests call the event handlers directly, and the dialog and the wait for the process to end are
/// stand-ins.
/// </summary>
public sealed class UnhandledExceptionHandlerTests : IDisposable
{
    private readonly TemporaryDirectory _appData = new();
    private readonly FakeTimeProvider _timeProvider = new(new DateTimeOffset(2026, 11, 22, 9, 30, 15, TimeSpan.Zero));
    private readonly RecordingLoggerProvider _logs = new();
    private readonly LoggerFactory _loggerFactory;
    private readonly ITelemetryClient _telemetry = Substitute.For<ITelemetryClient>();
    private readonly List<(Exception Exception, DateTimeOffset Time, string TraceId, string? LogFileName)> _dialogs = [];
    private readonly InvalidOperationException _exception = new("It failed.");
    private int _waits;

    public UnhandledExceptionHandlerTests()
    {
        _loggerFactory = new LoggerFactory([_logs]);
    }

    private string LogFilePath => _appData.Combine("Logs", "Bravo-20261122-080000-42.log");

    public void Dispose()
    {
        _loggerFactory.Dispose();
        _appData.Dispose();
    }

    // A crash before Main attaches the services can only be shown in the dialog.
    [Fact]
    public void OnUnhandledException_NothingAttached_ShowsDialogWithoutLogFile()
    {
        var handler = CreateHandler();

        Raise(handler, _exception);

        var dialog = Assert.Single(_dialogs);
        Assert.Equal((_exception, _timeProvider.GetUtcNow(), (string?)null), (dialog.Exception, dialog.Time, dialog.LogFileName));
        Assert.Matches("^[0-9a-f]{32}$", dialog.TraceId);
    }

    [Fact]
    public void OnUnhandledException_ObjectThatIsNotAnException_HandlesAnExceptionThatNamesIt()
    {
        var handler = CreateHandler();

        handler.OnUnhandledException(this, new UnhandledExceptionEventArgs("thrown text", isTerminating: true));

        var exception = Assert.Single(_dialogs).Exception;
        Assert.IsType<InvalidOperationException>(exception);
        Assert.Contains("thrown text", exception.Message, StringComparison.Ordinal);
    }

    [Fact]
    public void OnUnhandledException_ExceptionWhileHandlingOnSameThread_IsIgnored()
    {
        UnhandledExceptionHandler? handler = null;
        handler = CreateHandler(showDialog: () => Raise(handler!, new InvalidOperationException("Second.")));

        Raise(handler, _exception);

        Assert.Same(_exception, Assert.Single(_dialogs).Exception);
        Assert.Equal(0, _waits);
    }

    // The runtime ends the process as soon as a handler returns on any thread, so the handler on the second
    // thread must not return before the first one has finished.
    [Fact]
    public void OnUnhandledException_ExceptionOnAnotherThreadWhileHandling_WaitsForProcessToEnd()
    {
        UnhandledExceptionHandler? handler = null;
        handler = CreateHandler(showDialog: () =>
        {
            var other = new Thread(() => Raise(handler!, new InvalidOperationException("On another thread.")));
            other.Start();
            other.Join();
        });

        Raise(handler, _exception);

        Assert.Same(_exception, Assert.Single(_dialogs).Exception);
        Assert.Equal(1, _waits);
    }

    // The runtime then ends the process for the original exception, as it does for any unhandled exception.
    [Fact]
    public void OnUnhandledException_DialogCannotBeShown_ReturnsWithoutThrowing()
    {
        var handler = CreateHandler(showDialog: () => throw new InvalidOperationException("No dialog."));

        var exception = Record.Exception(() => Raise(handler, _exception));

        Assert.Null(exception);
    }

    // The user can leave the dialog open, so the crash is logged and sent before the dialog is shown.
    [Fact]
    public void OnUnhandledException_ServicesAttached_LogsCriticalRecordAndSendsCrashBeforeDialog()
    {
        var steps = new List<string>();
        _telemetry.When(telemetry => telemetry.TrackUnhandledException(_exception))
            .Do(_ => steps.Add($"sent after {_logs.Records.Count} log record"));
        var handler = CreateHandler(showDialog: () => steps.Add("dialog"));
        Attach(handler, LogFilePath);

        Raise(handler, _exception);

        Assert.Equal(["sent after 1 log record", "dialog"], steps);
        var record = Assert.Single(_logs.Records);
        Assert.Equal((LogLevel.Critical, 1), (record.Level, record.EventId.Id));
        Assert.Same(_exception, record.Exception);
        var dialog = Assert.Single(_dialogs);
        Assert.Equal((record.TraceId, "Bravo-20261122-080000-42.log"), (dialog.TraceId, dialog.LogFileName));
        _telemetry.DidNotReceive().TrackException(Arg.Any<Exception>());
    }

    // An exception that leaves a request or another traced operation gets the trace ID of that operation, so
    // its log records and the crash record can be found together.
    [Fact]
    public void OnUnhandledException_CurrentActivity_UsesItsTraceId()
    {
        var handler = CreateHandler();
        Attach(handler, LogFilePath);
        using var activity = new Activity("Bravo.Tests").Start();

        Raise(handler, _exception);

        var record = Assert.Single(_logs.Records);
        Assert.Equal(activity.TraceId.ToHexString(), record.TraceId);
        Assert.Equal(record.TraceId, Assert.Single(_dialogs).TraceId);
    }

    // The log file writes only W3C trace IDs, so the crash gets an activity of its own.
    [Fact]
    public void OnUnhandledException_CurrentActivityOfHierarchicalFormat_UsesNewW3CTraceId()
    {
        var handler = CreateHandler();
        Attach(handler, LogFilePath);
        using var activity = new Activity("Bravo.Tests").SetIdFormat(ActivityIdFormat.Hierarchical).Start();

        Raise(handler, _exception);

        var record = Assert.Single(_logs.Records);
        Assert.Matches("^[0-9a-f]{32}$", record.TraceId);
        Assert.NotEqual(default(ActivityTraceId).ToHexString(), record.TraceId);
        Assert.Equal(record.TraceId, Assert.Single(_dialogs).TraceId);
    }

    // Resolving the telemetry client reads the policies, which can fail.
    [Fact]
    public void OnUnhandledException_TelemetryClientCannotBeResolved_StillLogsAndShowsDialog()
    {
        var handler = CreateHandler();
        handler.Attach(
            _loggerFactory.CreateLogger<UnhandledExceptionHandler>(),
            LogFilePath,
            () => throw new InvalidOperationException("No policies."));

        Raise(handler, _exception);

        Assert.Equal(LogLevel.Critical, Assert.Single(_logs.Records).Level);
        Assert.Same(_exception, Assert.Single(_dialogs).Exception);
    }

    // Main attaches the services of the application, and a crash can happen after it disposes them, on a thread
    // that is still running.
    [Fact]
    public void OnUnhandledException_AfterServicesAreDisposed_StillShowsDialogWithLogFile()
    {
        var handler = CreateHandler();
        string logFilePath;
        using (var app = TestHost.CreateBuilder(_appData).Build())
        {
            handler.Attach(app.Services);
            logFilePath = app.Services.GetRequiredService<FileLoggerProvider>().LogFilePath!;
        }

        Raise(handler, _exception);

        Assert.Equal(Path.GetFileName(logFilePath), Assert.Single(_dialogs).LogFileName);
    }

    // The runtime raises the event on the finalizer thread, which must not wait while the exception is formatted
    // with the debug symbols. The handler logs the exception before it sends it.
    [Fact]
    public async Task OnUnobservedTaskException_Exception_LogsAndTracksItOnThreadPoolThread()
    {
        var tracked = new TaskCompletionSource<(Exception Exception, bool IsThreadPoolThread)>(
            TaskCreationOptions.RunContinuationsAsynchronously);
        _telemetry.When(telemetry => telemetry.TrackException(Arg.Any<Exception>()))
            .Do(call => tracked.TrySetResult((call.Arg<Exception>(), Thread.CurrentThread.IsThreadPoolThread)));
        var handler = CreateHandler();
        Attach(handler, LogFilePath);
        var exception = new AggregateException(new InvalidOperationException("It failed."));

        handler.OnUnobservedTaskException(this, new UnobservedTaskExceptionEventArgs(exception));

        var result = await tracked.Task.WaitAsync(TimeSpan.FromSeconds(30), TestContext.Current.CancellationToken);
        Assert.Same(exception, result.Exception);
        Assert.True(result.IsThreadPoolThread);
        var record = Assert.Single(_logs.Records);
        Assert.Equal((LogLevel.Error, 3), (record.Level, record.EventId.Id));
        Assert.Same(exception, record.Exception);
        Assert.Empty(_dialogs);
    }

    private static void Raise(UnhandledExceptionHandler handler, Exception exception)
    {
        handler.OnUnhandledException(handler, new UnhandledExceptionEventArgs(exception, isTerminating: true));
    }

    // The stand-in for the dialog records what it's given, and then runs showDialog.
    private UnhandledExceptionHandler CreateHandler(Action? showDialog = null)
    {
        return new UnhandledExceptionHandler(
            _timeProvider,
            (exception, time, traceId, logFileName) =>
            {
                _dialogs.Add((exception, time, traceId, logFileName));
                showDialog?.Invoke();
            },
            () => Interlocked.Increment(ref _waits));
    }

    private void Attach(UnhandledExceptionHandler handler, string? logFilePath)
    {
        handler.Attach(_loggerFactory.CreateLogger<UnhandledExceptionHandler>(), logFilePath, () => _telemetry);
    }
}
