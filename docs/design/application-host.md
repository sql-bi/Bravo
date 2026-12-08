# Application host

The application host is the code that starts Bravo. It parses the command line, builds the host, runs the main
form, and returns the process exit code. It also provides the information that other modules need about
the running application: whether it's a development or a release build, its version, its directories, and the
`--dev-*` command-line options.

The design follows two Microsoft patterns: `WebApplication` with its builder and options
([source](https://github.com/dotnet/aspnetcore/tree/main/src/DefaultBuilder/src)), and the .NET Generic Host in
a Windows Forms app
([Microsoft Learn](https://learn.microsoft.com/dotnet/desktop/winforms/advanced/how-to-use-host-builder)).

## How it works

`Program.Main` contains the entire startup sequence:

1. `UnhandledExceptionHandler.Install()` installs the handler of unhandled exceptions
   ([crash reporting](crash-reporting.md)).
2. `BravoApplicationOptions.Parse(args)` parses the command line and determines the build type.
3. `BravoApplication.CreateEnvironment(options)` creates the `BravoHostEnvironment`.
4. `AppInstance.FindOrRegisterForKey` registers the process as the current instance. If another instance is
   running, the process redirects its activation to that instance and returns
   ([single instance](single-instance.md)).
5. `TelemetrySession.Create()` creates the ID of this run for [telemetry](telemetry.md).
6. `BravoApplication.CreateBuilder(options, environment, instance, session)` registers the services for every
   module.
7. `builder.Build()` builds the host and configures the API middleware pipeline, and
   `exceptionHandler.Attach(app.Services)` gives the exception handler the logger, the log file, and the
   telemetry client.
8. `app.Run()` reads the policies and the user settings, applies the proxy to the process, starts the host,
   runs the main form's message loop until the form closes, stops the host, and returns the exit code from
   the message loop. While the form's message loop runs, `Run()` handles the activations that other starts
   redirect to this instance.

| Type | Project | Description |
| --- | --- | --- |
| `BravoApplicationOptions` | `Bravo.Desktop` | The options that come from the build and the command line |
| `BravoHostEnvironment` | `Bravo.Core` | Information about the running application. It's a singleton that any service can depend on |
| `BravoApplicationBuilder` | `Bravo.Desktop` | The composition root, built on `WebApplication.CreateEmptyBuilder` |
| `BravoApplication` | `Bravo.Desktop` | The host and the main form. `Run()` is defined here |
| `IMainForm`, `MainForm` | `Bravo.Desktop` | The main window, which displays the web UI in WebView2 ([main window](main-window.md)) |
| `MainFormDispatcher` | `Bravo.Desktop` | Invokes a callback on the main form's UI thread, or returns the form's window handle, for a service that runs on another thread |
| `IInstallationReader` | `Bravo.Core`, `Bravo.Platform.Windows` | Reads the information that the MSI package recorded in the registry when it installed the application |
| `ExitCode` | `Bravo.Desktop` | The process exit codes |

### Build types

A build is a release build only if it's built with `-p:BravoReleaseBuild=true`. Any other build is a development
build, including a Release configuration built on a developer machine. The project writes this property, the
semantic version, and whether the build is self-contained to the assembly metadata, and the application reads
them at startup.

A development build can run side by side with the installed application because it has its own `ApplicationId`,
which is part of the [single-instance key](single-instance.md#key-and-names), and its own data directory,
`%LOCALAPPDATA%\Bravo.Development`. A release build stores its data in
`%LOCALAPPDATA%\Bravo`.

The host's `IHostEnvironment` has the same environment name (`Development` or `Production`), application
name, and content root as `BravoHostEnvironment`.

### Command line

`Parse` never fails. If it can't read an argument, it adds an error message to
`AppActivationArguments.CommandLineErrors`, and the application starts with the values that are valid. `Run()`
publishes the activation arguments as the first host event, so the web UI can display the errors.

Power BI Desktop passes `--server`, `--database`, and `--ppid` when it starts Bravo as an external tool. The
`--dev-*` options are available only in a development build. A release build reports them as unknown arguments.

| Option | Effect |
| --- | --- |
| `--dev-data-folder` | Sets the data directory, `BravoHostEnvironment.AppDataDirectory` |
| `--dev-origin` | Adds an origin to the API's CORS policy |
| `--dev-connection-file` | Makes `ConnectionFileWriter` write the API address and token to this file while the host is running. If the file can't be written, the host logs a warning and starts anyway |
| `--dev-telemetry-endpoint` | Makes a development build send [telemetry](telemetry.md#connection-string) to this endpoint. Without it, a development build sends none |
| `--dev-browser-executable-folder` | Makes WebView2 use the runtime in this folder in place of the installed one ([main window](main-window.md#webview2)) |
| `--dev-update-feed` | Makes a development build read the [update feed](updates.md#update-feed) at this URL. Without it, a development build has no update feed |
| `--dev-policy-key`, `--dev-crash` | Parsed here. Each one takes effect in the module it belongs to |

### Host and main form

The builder starts from `WebApplication.CreateEmptyBuilder`, which adds no configuration sources, logging
providers, or server. The builder then adds Kestrel on the loopback address, a host lifetime that does nothing,
and the services for every module.

`Run()` ties the main form's lifetime to the host. If the host stops first, the form closes. If the form
closes first, `Run()` stops the host. When a `BackgroundService` fails, the host stops and `Run()` throws the
exception from the service, so the process terminates as it does for any other unhandled exception.

`IMainForm.RunMessageLoop` returns the process exit code, and `Run()` returns it from `Main`. The code is 0
unless a [WebView2 failure](main-window.md#failures) closed the form.

A form belongs to the thread that creates it, so only `Run()` resolves `IMainForm`, on the STA thread. A
service that needs the main form, for example to show a dialog that the form owns, depends on
`MainFormDispatcher`. `Run()` attaches the form to the dispatcher while the message loop runs.
`MainFormDispatcher.InvokeAsync` invokes a callback on the form's UI thread with the form's window handle, and
it returns `null` without invoking the callback if no form is attached, the form has no window handle, or the
form closes before the callback runs. `GetWindowHandleAsync` returns the window handle, or `null` in the same
cases, for a service that shows a window on another thread and makes the form its owner.

An exception on the UI thread leaves the message loop and `Run()`, which stops the host before the exception
leaves it ([crash reporting](crash-reporting.md#unhandled-exceptions)).

## Rules

- Keep `Main` synchronous. `[STAThread]` has no effect on an async `Main`, and Windows Forms and WebView2
  require an STA thread.
- Don't read or write files when you create the options or the environment.
- Use `BravoHostEnvironment.IsDevelopment()` to check the build type. Don't use `#if DEBUG` or the build
  configuration for this purpose.
- Never change `BravoHostEnvironment.ApplicationId`. An instance can find a running instance of a different
  version only if both use the same identifier.
- Never rename the data directory of a release build, `%LOCALAPPDATA%\Bravo`. Installed versions read the user
  settings there, and the uninstall deletes the directory by name
  ([installer custom actions](installer-custom-actions.md#data-directory)).
- Register services only through the builder constructor, which is the single composition root. Each
  module registers its services in an extension method on `IServiceCollection`, and the constructor calls that
  method.
- If a service needs the data directory, the version, or the build type, inject `BravoHostEnvironment`. If only
  one module needs a value, make it an option of that module and set it in the builder.
- Don't inject `IMainForm` into a service. Inject `MainFormDispatcher`, and handle a `null` result from
  `InvokeAsync` or `GetWindowHandleAsync`, which means that the application has no window.
- Don't let configuration files or environment variables change how the host behaves.
- To add a `--dev-*` option, add a property to `BravoApplicationOptions`, parse it in `Parse`, and apply it in
  the builder inside the check for a development build.
- Define exit codes in `ExitCode`. Never change the meaning of an existing value.
- Let the main form close when Windows asks it to. Restart Manager closes the application this way to replace
  its files during an installation, so a `FormClosing` handler must not cancel the close or wait
  ([Microsoft Learn](https://learn.microsoft.com/windows/win32/rstmgr/guidelines-for-applications)).
- Make sure hosted services can stop within 5 seconds after the main form closes. That's the shutdown timeout.

## Tests

The tests in `tests/Bravo.Desktop.Tests/Hosting` build the application the same way `Main` does, with a data
directory that belongs to the test. Tests that call `Run()` use a `FakeMainForm`. `BravoProcessTests` starts the
real `Bravo.exe`, always with `--dev-data-folder` and without the `WEBVIEW2_*` environment variables of the
process that runs the tests.
