# Crash reporting

When an exception reaches no handler, the process ends. Before it does, the host logs the crash, sends it as
[telemetry](telemetry.md) if telemetry is enabled, and shows a dialog that lets the user copy the details and
report the problem on GitHub. The host also logs and sends the exception of a task that faulted and that nothing
observed, which doesn't end the process.

The handler uses the notification that .NET provides for this purpose: `AppDomain.UnhandledException` lets an
application log an exception before the runtime reports it and ends the process
([Microsoft Learn](https://learn.microsoft.com/dotnet/api/system.appdomain.unhandledexception)). The dialog
follows the Windows guidelines for error messages
([Microsoft Learn](https://learn.microsoft.com/windows/win32/uxguide/mess-error)).

## How it works

`Main` installs the handler before anything else, and attaches the services of the application once they're
built:

1. `UnhandledExceptionHandler.Install()` sets the Windows Forms unhandled exception mode and subscribes the
   handler. From here on, a crash shows the dialog.
2. `Attach(app.Services)` gives the handler the logger, the log file, and the telemetry client. From here on,
   a crash is also logged and sent, and the dialog names the log file.

| Type | Project | Description |
| --- | --- | --- |
| `UnhandledExceptionHandler` | `Bravo.Desktop` | Handles `AppDomain.UnhandledException` and `TaskScheduler.UnobservedTaskException` |
| `UnhandledExceptionDialog` | `Bravo.Desktop` | The task dialog that a crash shows |
| `DevelopmentCrashTrigger` | `Bravo.Desktop` | Throws an unhandled exception at the place that `--dev-crash` selects |

### Unhandled exceptions

By default, Windows Forms catches an exception that leaves an event handler on the UI thread and shows a dialog
that lets the user continue. `Install` sets the unhandled exception mode to `ThrowException`, so the exception
leaves the message loop and `Run()` and reaches the handler like an exception on any other thread
([Microsoft Learn](https://learn.microsoft.com/dotnet/api/system.windows.forms.application.setunhandledexceptionmode)).
`Run()` stops the host before the exception leaves it.

The runtime raises `AppDomain.UnhandledException` on the thread whose exception is unhandled, and ends the
process when the handler returns. The handler:

1. Handles only the first crash. A crash on another thread at the same time waits until the process ends, and
   another exception on the same thread is ignored.
2. Logs a `Critical` record, event 1, with the exception.
3. Sends the exception with `ITelemetryClient.TrackUnhandledException`, which waits for the item to be sent
   ([telemetry](telemetry.md#what-the-host-sends)).
4. Shows the dialog, and returns when the user closes it.

The log record, the telemetry item, and the dialog have the same trace ID: that of the current activity, such
as the request that failed, or else that of a new activity. The log file writes only W3C trace IDs, so the
handler also starts a new activity when the current one uses another ID format.

A step that fails doesn't stop the next one, and the handler never throws. Because the runtime ends the
process, as it does for any unhandled exception, the exit code and what Windows records are those of any .NET
application. The runtime doesn't raise the event for an exception that corrupts the state of the process, such
as a stack overflow, so such a crash shows no dialog. A crash before `Attach`, or before the host starts, sends
no telemetry.

The runtime raises `TaskScheduler.UnobservedTaskException` when it collects a task that faulted and whose
exception nothing observed, and then continues
([Microsoft Learn](https://learn.microsoft.com/dotnet/standard/asynchronous-programming-patterns/task-exception-handling)).
The handler logs the exception as an `Error`, event 3, and sends it with `ITelemetryClient.TrackException`. It
does both on a thread pool thread, because the event is raised on the finalizer thread.

### Dialog

The dialog has the error icon, the product name as its title, and the heading `Bravo for Power BI ran into a
problem and needs to close`. Its text is what support needs first, because users send a screenshot of it: the
first lines of the message with the short name of the exception type, the version, the time in UTC, the trace
ID, which finds the crash in the log file, and the name of the log file.

| Button | Effect |
| --- | --- |
| Copy details | Copies the version, the time, the trace ID, the name of the log file, and the whole exception text to the clipboard |
| Report on GitHub | Opens the bug report form in the default browser, with the version and the trace ID filled in. The address becomes public with the issue, so it contains nothing from the exception |
| Close | Closes the dialog. The process then ends |

The message and the copied text are redacted with `PersonalDataRedactor`, as in telemetry, so the user can paste
them into a public GitHub issue. The footnote says so, and then says whether Copy details succeeded.

The exception can be unhandled on any thread, and the clipboard requires an STA thread, so the dialog runs on a
thread of its own while the handler waits. The dialog has no owner. After a crash on a thread other than the UI
thread, the main window therefore stays usable until the user closes the dialog. Closing the main window first
ends the process as a normal exit: with exit code 0, a log record that says so, and nothing that Windows
records as a crash.

The runtime raises the event before the crashing thread unwinds, so that thread still holds its locks, and the
dialog thread can block on one of them. If the dialog doesn't open within 10 seconds, or can't be shown, for
example because the exception can't be formatted, the handler shows a message box with the type of the
exception instead.

Windows Forms passes an exception from an event handler of a task dialog to `Application.OnThreadException`,
whatever the unhandled exception mode, and shows its own dialog. Both handlers of the dialog therefore catch
the failures that they can expect.

### Development crashes

In a development build, `--dev-crash=<place>` registers `DevelopmentCrashTrigger`, a hosted service that throws
an unhandled exception at that place: `start`, while the host starts; `window`, on the UI thread after the main
form is shown; `thread`, on a new background thread; `service`, in a hosted service after the main form is
shown; or `unobserved`, in a task that nothing awaits, after which the application keeps running.

## Rules

- Keep `UnhandledExceptionHandler.Install()` the first call in `Main` after
  `ApplicationConfiguration.Initialize()`. Don't handle `AppDomain.UnhandledException` or
  `Application.ThreadException` anywhere else.
- Never end the process from the handler, for example with `Environment.Exit` or `Environment.FailFast`. The
  runtime ends it when the handler returns.
- Redact everything that comes from the exception before the dialog shows it or copies it. Don't put anything
  from the exception in the address of the bug report form.
- Don't resolve `ITelemetryClient` in `Attach`. The handler resolves it only when it sends an exception, because
  `Run()` must be the first to read the policies ([settings and policies](settings-and-policies.md#rules)).

## Tests

The tests in `tests/Bravo.Desktop.Tests/Diagnostics` never call `Install`, which would subscribe the handler to
the test process. They call its event handlers directly, with stand-ins for the dialog and for the wait for the
process to end. One test of `UnhandledExceptionDialogTests` shows the dialog on a thread pool thread and closes
it as soon as it's created.

`BravoProcessCrashTests` starts the real `Bravo.exe`. A test that makes the process end with an unhandled
exception runs only on a GitHub Actions runner, because Windows Error Reporting can report the crash of a
process on the machine that runs the test. It checks the telemetry item, the `Critical` record, the dialog, and
the exit code. The test for an unobserved task exception runs everywhere.
