# Architecture

Facts that hold across several files of the system and that no single file shows. This file covers the network
(the connections of the host and of WebView2, their proxy and its credentials), the user settings, the
administrator policies, the diagnostics (the log, the crash reports and the crash reporter), telemetry, the
update check, the startup sequence, the single instance, the reports of Power BI Desktop, the connections to
the Analysis Services engine of a model (tabular sessions), the main window with WebView2, the HTTP API
between the web UI and the host, the tests and the build of the web UI, the installer
(the MSI packages and their custom action library), the projects and the repository layout, the build rules,
CI and the release workflow.

## Components

Five projects under `src/`, each with its tests in `tests/<project>.Tests`:

- `Bravo.Core` (`net10.0`): the use cases, the model, and an interface for everything that a use case needs
  from outside the process. It references no project.
- `Bravo.Api` (`net10.0`): the HTTP API that the web UI calls. It references `Bravo.Core`.
- `Bravo.Platform.Windows` (`net10.0-windows`): the implementations that call Windows and need no window, such
  as `RegistryPolicyReader`. It references `Bravo.Core`.
- `Bravo.Desktop` (`net10.0-windows`): `Bravo.exe`, with the main window, WebView2, the dialogs and the only
  composition root. It references the other three.
- `Bravo.Setup` (`net462`): the custom action library of the MSI packages. It references no project, and none
  references it.

Dependency rules:

- A project references only the projects named above: `ProjectReferenceRule` (`tests/Bravo.Architecture.Tests`)
  fails on any reference that `ProductionProjects.AllowedReferences` does not list.
- `Bravo.Core` and `Bravo.Api` call no Windows-only API. The build reports such a call as CA1416, and the
  `build-and-test-linux` job builds and tests both projects on Linux. Code that needs Windows gets an interface
  in `Bravo.Core` and its implementation in `Bravo.Platform.Windows`, or in `Bravo.Desktop` when it needs the
  main window or the UI thread. Set aside: one Windows-specific target framework for every project, with
  platform checks at run time, because the compiler would no longer keep Windows APIs out of `Bravo.Core`.
- No static mutable state: state belongs to a service that the dependency injection container creates.
  `StaticMutableStateRule` fails on a static field whose value can change.

## Invariants

- No component builds an `HttpClient` or an `HttpMessageHandler` of its own: a component that calls a server
  takes its client from `IHttpClientFactory`. `AddNetwork`
  (`src/Bravo.Desktop/Network/NetworkServiceCollectionExtensions.cs`) gives every client of the factory the
  handler that has the proxy of the settings, the credentials for a proxy server and the error codes of
  `NetworkFailure`. A client built elsewhere has none of the three. No tool enforces it.
- A component whose `HttpClient` has a time-out reports the time-out itself, with `NetworkFailure.TimedOut`, as
  `HttpReleaseFeed` does. `HttpClient` ends such a request by cancelling it, and `NetworkFailureHandler` cannot
  tell that cancellation from one of the caller: the handler gives a time-out no code.
- No code checks the certificate of a server, or turns its check off. .NET checks it against the certificate
  stores of Windows, and the application has no list of certificates of its own. A certificate that Windows
  does not trust is the error `SecureConnectionFailed`. No tool enforces it.
- The page calls one server outside the machine, the endpoint of its telemetry. `WebViewProxy` computes the
  proxy of the webview for that one address, and gives the credentials of the user only to the proxy server on
  the way to it. A second server needs a change of `WebViewProxy` first.
- Only the code in `src/Bravo.Desktop/WebView/` references `Microsoft.Web.WebView2`. `MainWindow` and the rest
  of the host use `WebViewHost`, so replacing the browser engine means rewriting that folder. No tool enforces
  it. Set aside: an engine-neutral interface, which has no second implementation to shape it.
- Code opens a web page only through `IBrowserLauncher`. `DefaultBrowserLauncher` refuses a URL that
  `TrustedSites` does not contain, and no other code starts a process with a URL. The web UI opens a link, and
  the download of an update, through `POST /browser/open`. No tool enforces it.
- Code opens a Power BI Desktop file only through `IDesktopFileLauncher`. `DesktopFileLauncher` refuses a path
  that `DesktopFilePath.IsValid` rejects, and a path that is not an existing file. `DefaultBrowserLauncher` and
  `DesktopFileLauncher` are the only code that starts a process with `UseShellExecute`. The web UI opens the
  file that the user chose with `POST /files/choose` through `POST /power-bi/desktop/reports/open`. No tool
  enforces it.
- A use case connects to an Analysis Services engine only through `ITabularSessionFactory`, and the host
  connects only to a server that it knows from a source other than the request: the engine of a Power BI
  Desktop instance that runs at that moment, or a server that an activation request named (`ActivatedServers`,
  which `ActivationPump` fills). `DesktopReportDataSource.Resolve` has the rule and its reason, pinned by
  `DesktopReportDataSourceTests`. The list of the reports connects only to the engines that the host itself
  finds (`DesktopEngineProbe`). No tool enforces that no other code connects.
- No test of the network under `tests/` reaches a server outside the machine, asks a name server for a name, or
  depends on the proxy that its machine has when the test starts. Its proxy is `TestProxy`, a proxy server on
  the loopback address that answers every request itself. The test names it in the settings of the
  application, or in the variable `HTTP_PROXY` of the executable that it starts. On a runner of GitHub Actions
  alone, `BravoSystemProxyTests` names it in the Internet settings of Windows, and puts back what it found. The
  addresses that a test asks for end in `bravo.test`, which only that proxy answers. `BravoExecutable` removes
  the proxy variables of the environment of the tests from every start. The window tests under
  `web/window-tests/` follow the same rule, with servers of their own on the loopback address
  (`UpdateFeedServer`, `TestProxyServer`, `TestIngestion`), and `start.spec.ts` fails if the web UI sends a
  request to an origin other than its own and the host API while it starts.
- A policy is never written to the user settings, and `/options` never returns it. The settings file and
  `/options` hold only what the user chose, so the user's choice applies again when an administrator removes
  the policy. A policy is applied where its setting is used. In the host, a component whose behavior a policy
  controls takes `ApplicationPolicies` as a dependency, as `UpdateCheck` and `HostExceptionTelemetry` do, and
  `TelemetryConsent.Of` combines the policy with the user setting. In the web UI,
  `OptionsController.getOption` returns the policy value when a policy is configured, and the options dialog
  disables the option. Microsoft recommends the same separation for
  [policy-aware settings](https://learn.microsoft.com/windows/apps/get-started/line-of-business/policy-aware-settings).
  The window test `policies.spec.ts` checks that a save made while policies are configured keeps the user's
  values in the settings file. No tool enforces the rest.
- No test under `tests/` or `web/window-tests/` reads or writes the settings file or the policy keys of the
  installed application, except on a GitHub Actions runner. These tests run a development build, which uses a
  data folder of its own and reads no policy key unless one is passed on its command line (`DataFolder.For`,
  `PolicyKeys.For`). A test that starts the application passes a temporary data folder with
  `--dev-data-folder`. A test that needs policies writes them to a key of its own under
  `HKEY_CURRENT_USER\Software\Bravo.Tests` and deletes the key afterwards (`TemporaryRegistryKey`,
  `web/window-tests/policy-key.ts`). On a runner only,
  `RegistryPolicyReaderTests.Read_ApplicationKeys_ReadsTheComputerThenTheUserValueByValue` writes the real
  policy keys (`HostedRunner.SkipElsewhere`). The package tests, `installer/tests/Test-Packages.ps1`, also run
  only on a runner: they install the release packages, write the computer policy key and write to the real
  data folder. Likewise, only on a runner does a test write to the Windows Event Log (one test of
  `HostLogTests`) or crash a process (`BravoCrashTests`): each crash leaves a Windows Error Reporting report on
  the computer. Only on a runner, whose processes are elevated, do the window tests write a WebView2 machine
  policy, `AdditionalBrowserArguments` for `Bravo.exe` (`web/window-tests/webview-settings.ts`); elsewhere an
  elevated run fails. No test sends telemetry to an Application Insights resource: a development build has no
  connection string unless `--dev-telemetry-endpoint` names an endpoint (`TelemetryOptions.For`), which in a
  test is on the loopback address (`TestIngestion`), and the package tests disable telemetry before they
  install a release build, with `INSTALLERTELEMETRYENABLED=0` and the `TelemetryEnabled` policy. No test reads
  the published update feed: a development build has no update feed unless `--dev-update-feed` names one
  (`AddUpdates`), and a test names a feed that the test itself serves. No test uses the single-instance names
  of the installed application: a test creates names of its own (`TestInstance.CreateNames`, `OwnedInstance`),
  and a test that starts `Bravo.exe` starts a development build, whose `BuildIdentity.ApplicationId` is
  different.
- The log never contains the API token, a password or other credentials, the body or the headers of a request,
  or the query string of a URL. Two choices keep them out: libraries are logged from `Warning`, because at
  `Information` ASP.NET Core and `HttpClient` log every request with its URL (`HostLog.Configure`), and
  `BravoExceptionHandler` logs the path of a request without its query string. New logging code must keep them
  out too. `DesktopHostApiTests.Log_SecretsThatRequestsCarry_AreNeverRecorded` sends a marker value as a bearer
  token, in a query string and as a proxy password, and finds it in no log record. Personal names are not
  removed from the log, which can contain a path in the user profile: `PersonalNames` is applied only to the
  crash report and to the exceptions that the host sends as telemetry.
- No code uploads a log file or a crash report. Telemetry, when a policy or the user allows it, sends
  exceptions and never a file. The exception of a crash is sent by the crash reporter
  (`CrashReportSubmission`), never by the process that crashes. The host sends an exception only where code
  calls `IExceptionTelemetry.Track`: no logging provider forwards log records to Application Insights, because
  it would need rules against duplicate items and against a loop on its own log records.
- Code that logs outside an HTTP request starts an `Activity` of its own and stops it when its work ends, as
  `Program.Main`, `HandOverListener`, `FileUserSettingsStore.Read` and `WebViewHost` do. `HostLogger` takes the
  trace ID of a log record from `Activity.Current`: without an `Activity` the record has no trace ID, and an
  `Activity` that stays current gives its trace ID to the unrelated records that follow. During a request the
  `Activity` is the one of ASP.NET Core, whose trace ID is in the `traceId` of a problem details response: the
  trace ID that a user reports with an error finds the log records of that request. No tool enforces it.

## Guarantees toward the outside

- The credentials of the proxy server that a user entered in 1.0.x are found after the upgrade. They are one
  generic credential of the Windows Credential Manager, named `Bravo for Power BI/proxy`: the user name as
  text, `domain\user` for a user of a domain, and the password as its UTF-16 characters without a terminator.
  `WindowsProxyCredentialStoreTests` pins the form of the credential, on a runner of GitHub Actions only. No
  test pins its name.
- The settings that a user saved with 1.0.x are read after the upgrade, and a 1.0.x that runs later, as a
  portable copy or after a downgrade, reads the settings that 1.1.0 saved. Both versions read and write the
  same file, `%LOCALAPPDATA%\Bravo\usersettings.json`, in the JSON format of 1.0.x: the same member names,
  enums as numbers, UTF-8 without a byte order mark. 1.1.0 writes back the members that it does not know, such
  as `updateChannel`. Pinned by `DataFolderTests` and `BuildIdentityTests` (the folder),
  `DesktopHostTests.Build_SettingsOfTheUser_AreTheFileOf1014InTheDataFolder` (the file name),
  `UserSettingsDocumentTests` and `FileUserSettingsStoreTests` (the format, read and written), and
  `web/window-tests/settings.spec.ts` (the running application). The two C# test classes use `Release1014`,
  which holds two files as 1.0.14 writes them and a reader with the types and the serializer options of
  1.0.14. No test reads a file that an installed 1.0.14 wrote: `installer/tests/Test-Packages.ps1` only checks
  that an upgrade leaves a file of its own unchanged.
- A policy that an administrator deployed for 1.0.x is read by 1.1.0 without a new deployment. The policies are
  registry values under `Software\Policies\SQLBI\Bravo\OptionSettings`, read value by value in
  `HKEY_LOCAL_MACHINE` and then in `HKEY_CURRENT_USER`, with the value names, types and values of 1.0.x
  (`RegistryPolicyReader`). Pinned by `PolicyKeysTests` (the key path in both hives) and
  `RegistryPolicyReaderTests` (the value names, types and values, and the precedence). Reading the real keys
  is tested only on a GitHub Actions runner, by one test of `RegistryPolicyReaderTests` and by
  `installer/tests/Test-Packages.ps1`.
- The administrative templates that administrators import are `policies/bravo.admx` and `policies/sqlbi.admx`,
  with their strings in `policies/en-US/`. They define the five policies of the 1.0.x templates with the same
  key, value names and values, so a policy configured with the 1.0.x templates is the same policy in these.
  `UpdateChannel` stays in the templates, marked obsolete, although the application no longer reads it: an
  administrator who configured it with the 1.0.x templates can still find it and set it to Not Configured.
  Pinned by `PolicyTemplateTests`. A new revision of the templates has a cost for administrators who use
  Intune: importing a changed ADMX file with the same namespace fails until they delete the profiles that use
  the old file and the old file itself
  ([Microsoft](https://learn.microsoft.com/intune/device-configuration/settings-catalog/import-custom-admx-templates)).
- Users and support staff read the diagnostics of a run in the log folder, `Logs` in the data folder:
  `%LOCALAPPDATA%\Bravo\Logs` for the installed application.
  - The log file is `Bravo-<start>-<process ID>.log`, with the start of the run in UTC as `yyyyMMdd-HHmmss`:
    UTF-8 text without a byte order mark, with CRLF line endings. A log record is the line
    `<UTC time> <level> <trace ID or -> <category>[<event ID>] <message>`, followed by the further lines of its
    message and by its exception, each indented by four spaces. Pinned by `RunFilesTests` and `LogFileTests`
    (the name), `HostLogTests` (the folder) and `LogFileLineTests` (the line). No test pins the encoding.
  - The crash report has the name of the log file of its run with the extension `.crash.json`. It is JSON with
    a `format` number, 2 today, which increases when a reader of the earlier format would misread a report.
    Pinned by `CrashReportFileTests`: the name, the member names of format 2, and reading a report of format 1.
  - Warnings and errors also go to the Application log of the Windows Event Log, under the event source
    `.NET Runtime` with event ID 1000, where an organization can collect them with its own tools. Pinned by
    one test of `HostLogTests`, on a GitHub Actions runner only.
- Queries on the Application Insights resource of 1.0.x read the telemetry of all versions together. 1.1.0
  sends to that resource (`ReleaseTelemetry`) with the names and values of 1.0.x: the user ID, the custom
  properties, the installer events `Install` and `Uninstall`, and the event, page view and metric names of
  the web UI. Pinned by `TelemetryIdentityTests`, `TelemetryContextTests` and `InstallationTelemetryTests`. No
  test pins the resource, or the names of the web UI, which are literals at the call sites of `Telemetry`
  (`web/controllers/telemetry.ts`).
- Telemetry is sent only with consent. The `TelemetryEnabled` policy decides when it is configured, otherwise
  the user setting, and a change of the setting applies while the application runs. With the setting disabled
  and no policy, the crash reporter sends a crash only when the user clicks Send. The installer events follow
  only the choice made in the installer. Pinned by `TelemetryConsentTests`, `HostExceptionTelemetryTests`,
  `CrashReportSubmissionTests`, `InstallationTelemetryTests` and `web/window-tests/telemetry.spec.ts`.
- An exception that the host or the crash reporter sends never contains the computer name, the user name, the
  user profile path, or the text inside a sensitive tag such as `<pii>`. Pinned for the host by
  `HostExceptionTelemetryTests`: `Track_PersonalAndSensitiveTexts_NeverLeaveTheComputer` and
  `Track_AnyException_NamesTheComputerByItsHashOnly`.
- An installed 1.1.0 finds its update as an installed 1.0.x does: at the same feed URL, in the feed members
  `version`, `download` and `changelog`, and under the file name that it derives from `download` for its own
  kind of copy. A release must therefore keep the URL, the three members and its
  six file names while installed copies of either version exist. `version` is the four-part file version,
  which an installed copy compares with its own: each release needs a higher file version than every earlier
  release, its own previews included. Pinned by
  `UpdatesServiceCollectionExtensionsTests` (the URL), `ReleaseFeedDocumentTests` (the members),
  `UpdateFileTests` (the names) and, for what a release writes, `release/tests/Test-Release.ps1`. No test
  compares the file versions of two releases.
- The branch protection of `main` requires the status check `build-and-test`, which is the ID of a job in
  `.github/workflows/ci.yml`. The job keeps its ID and gets neither a `name` nor a matrix, so that the name of
  the check stays the same. No test pins it.
- All releases from 1.1.0 on form one single instance for each user and Windows session: a process of one
  release hands its activation request over to a running instance of another release. A release must therefore
  keep `BuildIdentity.ReleaseApplicationId`, the mutex and pipe names of `InstanceNames`, the header of
  `HandOverFrame` and the JSON payload of `ActivationPayload`. An incompatible change increments
  `HandOverFrame.Version`, and the owner rejects a version that it does not support. Pinned by
  `BuildIdentityTests` (the identifier), `InstanceNamesTests` (the names), `ActivationPayloadTests` (the
  payload) and `HandOverListenerTests.RunAsync_RequestOfAnotherProtocolVersion_RefusesIt`. No test pins the
  bytes of the header or the values of `HandOverReply`.
- An MSI package upgrades a running application without a restart of Windows, because the application closes
  when Restart Manager asks: it answers `WM_QUERYENDSESSION` with `TRUE` and exits with code 0 after
  `WM_ENDSESSION`. No code handles the two messages: Windows Forms does, and closes the main window. A
  `FormClosing` handler that cancels the close or waits for the user would break a silent upgrade. Pinned by
  `BravoProcessTests.EndSession_AskedAsRestartManagerAsks_IsAllowedAndEndsTheProcessWithSuccess` and, with
  real packages, by `Test-InstallUpgradeRemove` in `installer/tests/Test-Packages.ps1`, which installs another
  build silently while the application runs.
- An installed 1.0.x, and a deployment that an administrator wrote for the MSI packages of 1.0.x, work with
  the packages of 1.1.0. 1.1.0 replaces an installed 1.0.x through a Windows Installer major upgrade, so it
  ships as MSI packages with the UpgradeCode of 1.0.x. Besides the release file names of the entry on the
  update feed, above, the packages keep from 1.0.x: the product names; the default installation folders; the
  public properties and their command-line values (`INSTALLFOLDER`, `DESKTOPSHORTCUTENABLED`,
  `PROGRAMMENUSHORTCUTENABLED`, `INSTALLERTELEMETRYENABLED`, `APPLICATIONTELEMETRYENABLED`,
  `TELEMETRYUSERID`); the registry key `Software\SQLBI\Bravo` and its value names; the `name` and the
  `arguments` of the Power BI Desktop external tool registration. The values are in `installer/Package.wxs`
  and in `ExternalToolRegistration`. Pinned by `installer/tests/Test-Packages.ps1`, on a GitHub Actions
  runner only: it upgrades an installed 1.0.14, per machine and per user (`Test-UpgradeFromPrevious`), passes
  one command line to 1.0.14 and to 1.1.0 and compares the results (`Test-PublicProperties`, per machine
  only), and checks every name after each installation (`Assert-Installed`). `ExternalToolRegistrationTests`
  pins the registration. No test installs with `INSTALLERTELEMETRYENABLED=1`.

## Choices

- The repository is laid out by toolchain. A component with its own toolchain has its own top-level folder, as
  `web/` and `installer/` do; a .NET project goes under `src/`, and its tests under `tests/`. Set aside: one
  folder for each component with its sources and tests inside, which leaves shared .NET code without a place;
  tests next to the code under `src/`, where the build rules of the test projects
  (`tests/Directory.Build.props`) would need conditions on project names.
- A code rule that a tool can check is enforced by the build or by a test, with no baseline and no exception
  list: coding agents write the code, and a rule that only a document states gets broken. A rule that no
  analyzer covers is an architecture test (`tests/Bravo.Architecture.Tests`). Set aside: third-party analyzer
  packages, whose rules overlap those of the .NET SDK analyzers; an architecture test library, in place of
  tests that read the assemblies with reflection.
- One `ProxySelection` is made from the proxy settings when the host starts, and it is the only code that
  turns those settings into a proxy. It reaches the connections in three ways: the handler of every client of
  `IHttpClientFactory`; the default proxy of the process, `HttpClient.DefaultProxy`, for a client that the host
  does not create, such as the one of a library, which `DesktopHost.Run` and the reporter of a crash set before
  any request; the browser arguments of the webview (`WebViewProxy`). So the proxy does not change while the
  application runs: a change of the proxy options applies at the next start, as the options tell the user.
  The Analysis Services client library takes the second way: `TabularSessionFactoryProxyTests` sets the
  default proxy of its test process, and finds the request of the library at the test proxy. The same call,
  `ProxySelection.ApplyToProcess`, sets `DistributedContextPropagator.Current` to a propagator that writes no
  header: a client of a library then does not send the trace ID of the host in a `traceparent` header, as the
  handlers of `IHttpClientFactory` do not. A client takes that setting when it is created, so the call comes
  before any such client exists; the same test finds no `traceparent` in the request of the library.
  Set aside: a proxy that changes while the application runs. It would replace the handlers under the requests
  in flight, and a library's own client, which takes the default proxy at its first request and keeps it, would
  not follow.
- 1.1.0 reads and writes the settings file of 1.0.x in place and in its format, instead of migrating the
  settings to a new file or a new format. A 1.0.x can run after 1.1.0 for the same user, as a portable copy or
  after a downgrade, and it must find current settings that it can read. The constraints that follow from this
  are in the comments of `UserSettingsDocument`: enums as numbers, no format version, unknown members written
  back. Set aside: a new versioned file, migrated once, because the two files drift apart and a downgrade
  loses the changes made after the migration; a new format in the same file, because 1.0.x could not read it.
- The policies are read once per process, before anything uses them, and do not change while the process
  runs. `Program.Main` reads them before it builds the host, which registers them as one immutable
  `ApplicationPolicies` singleton. The web UI reads `GET /policies` once, when it starts. The crash reporter,
  a separate process, reads them itself in `CrashReportSubmission`. A policy that changes while the
  application runs therefore takes effect at the next start. A policy key that exists but cannot be read stops
  the start with `ExitCode.PoliciesUnreadable`, instead of counting as not configured: a restriction that an
  administrator set would otherwise disappear without notice. Set aside: following policy changes while the
  application runs, which needs a registry change notification, a host event and a reload of the web UI.
- An unhandled exception on any thread ends the process: the application never continues after one.
  `LastChanceExceptionHandling` passes the first one to `CrashReporting`, which writes the crash report and a
  critical log record, starts the crash reporter and returns. The .NET runtime then terminates the process as
  it does for any unhandled exception. The exception of a failed `BackgroundService` is rethrown to end the
  process the same way (`DesktopHost.ThrowIfAServiceFailed`). Three failures are logged and do not end the
  process: an unobserved task exception, an unexpected exception in a request (status 500), and a WebView2
  process failure that `WebViewFailurePolicy` recovers from. The crash reporter is a second process of the same
  executable, started with `--crash-report <path>` (`CrashReporter`), because the UI thread or WebView2 of the
  process that crashed may be broken. Set aside: the dialog in the process that crashes, as in 1.0.x, whose
  modal message loop runs the event handlers of the broken window and keeps the runtime from terminating the
  process until the user closes it; a separate reporter executable, one more file to sign and install for
  nothing that a mode of `Bravo.exe` cannot do; memory dumps and Windows Error Reporting settings, because a
  dump holds personal data and those settings need an administrator.
- The application reports an update and does not install it: the web UI opens the download URL in the default
  browser, and the user runs the downloaded file. Set aside: downloading, verifying and running the MSI package in the
  application, which needs progress reporting and temporary files and still shows an elevation prompt for a
  per-machine installation; a silent update in the background, which needs an elevated service for a
  per-machine installation and removes the administrators' control over the installed version.
- The web UI is the same page in the main window and in a browser, with no code path of its own for either.
  Whoever serves the page defines `window.bravoHost`, a frozen object with the base URL (`address`) and the
  token (`token`) of the API, before any script of the page runs: `PageConnectionScript` through WebView2,
  `web/dev-server.mjs` for a browser. `start` in `web/main.ts` reads it, and everything else goes through the
  HTTP API. In the main window, WebView2 serves the page from the `wwwroot` folder under the virtual host name
  `bravo.invalid` (`PageAddress`): the origin is constant, so `localStorage` survives a restart.
  `WebViewHostTests` pins the object in WebView2; no test pins the one of the development server. Set aside:
  the page served by the API at `http://127.0.0.1:<port>`, an origin that changes with the port, which Windows
  assigns at every start; WebView2 web messages and host objects, which a browser does not have.
- The web UI reaches the host only through an HTTP API (`src/Bravo.Api`), which Kestrel serves on `127.0.0.1`
  in the installed application as in development. Two requirements
  need a transport that works outside WebView2: the web UI runs in an ordinary browser against a real host, and
  the published Visual Studio Code extension calls the host over HTTP. The routes of the extension do not exist
  yet (backlog B-17), and no test pins them. No other program depends on the API: the host and the web UI ship
  together, so a route or a type changes without a version, in the commit that changes
  `src/Bravo.Api/openapi.json`. Set aside: requests intercepted in WebView2 with `WebResourceRequested` and
  forwarded to Kestrel over a named pipe, which opens no TCP port but serves neither a browser nor the
  extension.
- The host finds the reports of Power BI Desktop when a request asks for them, and keeps nothing between two
  requests: `GET /power-bi/desktop/reports` reads the processes and the TCP listeners of the computer each
  time, and connects to the Analysis Services engine of each instance to read its database
  (`DesktopReportSource`, `DesktopEngineProbe`). The web UI identifies the document of a report by the server
  name and the database name of the list (`Doc.getId`), so a report whose engine loads another file is another
  document. A report that the list gives without a server, such as one with a live connection, is identified
  by its process ID. The web UI decides when to ask, on a timer of its own
  (`web/controllers/pbi-desktop.ts`). The web UI also resolves an activation: it finds the report of the
  `--server` argument in the same list (`HostEvents.openReport`), so the `Activation` event and the hand-over
  payload carry no report, and `--ppid` is parsed and not used. Set aside: a background service that watches
  the processes and publishes a host event, which nothing needs while the web UI polls; the report resolved by
  the host from the parent process of the started process, as in 1.0.x, which the single-instance owner cannot
  read for a start that was handed over to it.
- One exception to the previous choice: `POST /power-bi/desktop/reports/open` reads the list in the host,
  every second within the request, until the report of the file appears (`DesktopReportOpening`). The rule
  that recognizes that report is then in one place, which the route of the Visual Studio Code extension
  (backlog B-17) also needs. Set aside: a route that only starts the file and a web UI that polls the list,
  which puts the rule in the web UI and a second copy of it in the host for the extension.
- `src/Bravo.Platform.Windows/PowerBIDesktop/` is an independent component, as
  [AGENTS.md](../AGENTS.md#code) defines one: it references no type of the application outside its folder.
  `DesktopReportSource`, which maps its result to the types of `Bravo.Core`, and the code that opens a tabular
  session (`TabularSessionFactory`, `DesktopReportDataSource`) are the only code that uses it. No tool enforces
  it.
- `Bravo.Core` references the Analysis Services client library, and a use case reads and changes a model
  through its Tabular Object Model, on the `ITabularSession` that it opens for one operation. Only the TCP
  transport of the library needs Windows: the code that connects is in `Bravo.Platform.Windows`
  (`TabularSessionFactory`, and `DesktopEngineProbe` for the list of the reports). A test of a use case gets a
  model without an engine from `InMemoryTabularSession`, whose tests also prove on the `build-and-test-linux`
  job that the library builds a model there. Set aside: the library in `Bravo.Platform.Windows` alone, which
  moves every use case that reads a model out of `Bravo.Core`.
- The web UI has two kinds of tests. The Vitest unit tests (`web/tests/`) run one module in jsdom, with mocks
  in place of `main.ts` and of the host (`fetch` or the generated API client): they prove the logic of the
  module, and nothing about rendering, CSS or a real request. The window tests
  (`web/window-tests/`) run Playwright against the web UI in the WebView2 control of a real `Bravo.exe`, which
  talks to its own host: they prove the startup, the requests with CORS and the API token, and what the user
  sees. Set aside: reference screenshots in the repository, because browser rendering varies with the machine
  ([Playwright](https://playwright.dev/docs/test-snapshots)); window tests against the page in a browser,
  which is not the WebView2 control that ships.

## Checked by hand

No test covers these. A change of the network is checked by hand on the first three, a change of the crash
handling or of the crash reporter on the next three, a change of telemetry on the seventh, a change of the
update check on the eighth, a change of the single instance on the ninth, a change of the theme of the main
window on the tenth, a change of the CORS policy, of the API token or of `hostFetch` on the eleventh, a change
of the build tools of the web UI on the next two, a change of the MSI packages or of their custom actions on
the fourteenth, a change of the code that finds Power BI Desktop, connects to its Analysis Services engine or
opens a file in it on the fifteenth, a change of the release workflow or of the signing scripts on the last one:

- A real proxy server of an enterprise, an auto-configuration script of an organization, and a network that
  inspects the connections with a certificate of its own.
- A proxy server that asks the webview for credentials with Digest, or with NTLM that the Windows user does not
  satisfy.
- The dialog box of Windows that asks for the credentials of the proxy server: no test shows it.
- A crash of the installed application: the crash report, the critical log record and the dialog of the crash
  reporter.
- The buttons of the crash reporter dialog: Send, Report on GitHub with the issue form that it opens in the
  browser, Copy details and Open folder.
- The entry that the .NET runtime writes to the Windows Event Log when the process crashes.
- The telemetry of a release build in the Application Insights resource: the items of the host, of the web UI
  and of the installer.
- The update check of an installed copy: the system sound, the download that opens in the default browser, and
  the release file chosen from the `installFolder` registry value that the MSI package wrote.
- The single instance with real elevation and a real foreground window. A second start while the owner runs
  elevated, or the reverse, shows the message box of `HandOverFailure.AccessDenied`. A second start at the same
  elevation level brings the main window to the foreground. The tests replace the elevation with an access
  control list that denies access, and none checks which window is in the foreground.
- The title bar of the main window in the dark and in the light theme. `ColorModeInteropTests` checks that
  Windows accepts the attribute and which messages `RedrawFrame` sends, not what Windows draws. Windows 10 is
  checked separately: only there `MainWindow.ApplyFrame` calls `ColorModeInterop.RedrawFrame`, and
  `TryUseDarkFrame` can fall back to the attribute of the earlier Windows 10 versions.
- The web UI in Chrome or Edge against a development build (the steps are in `web/AGENTS.md`). The window tests load the web UI in WebView2 only,
  and no test loads it from the development server.
- The rendering of the web UI after a change of webpack, of a loader or of Less: the screenshots of the bundle
  before and after the change, compared with `npm run screens`. No test compares screenshots, and CI does not run the
  command.
- The web UI of a release build. The window tests load the development bundle, and the package tests
  (`installer/tests/Test-Packages.ps1`) start the installed application but check only what the host does: no
  test proves that the release bundle starts.
- The dialogs of the MSI packages (`installer/Dialogs.wxs`), and an installation outside the conditions of
  the package tests, which install silently, as an administrator, on a current Windows Server: an
  installation on a Remote Desktop Session Host, one in the system context of a deployment tool, and the
  custom actions on .NET Framework 4.6.2.
- The reports of a real Power BI Desktop, in the Connect dialog and when Power BI Desktop starts the
  application from its External Tools ribbon: the build of the installer, the build of the Microsoft Store and
  the edition for Power BI Report Server, several instances at once, an instance that runs elevated, an
  instance whose engine listens on one loopback address alone, a report with a live connection, a report that
  was never saved, Power BI Desktop in a language other than English, and
  a Remote Desktop Session Host where another user runs Power BI Desktop. For each of them: the database name
  and the connection mode of the list, and a tabular session opened on its model. The tests give
  `PowerBIDesktopInstanceDiscovery.SelectProcesses` and `Match` processes, sessions and TCP listeners as data,
  and read the real ones only as the computer of the test has them: no test starts Power BI Desktop. No test
  has an Analysis Services engine either: `DesktopEngineProbe.Classify` gets a compatibility mode and database
  names as data, and the tests of `DesktopEngineProbe.Probe` and of `TabularSessionFactory` connect to loopback
  ports that they opened or closed themselves. Three tests list the reports through the real host
  (`DesktopHostApiTests.Reports_OfTheComputerOfTheTest_AreListedWithTheirProcessAndConnectionMode` and one
  test each of `web/window-tests/reports.spec.ts` and `activation.spec.ts`): on a computer where Power BI
  Desktop is open, they connect to its engine and read the names of its databases. The Browse link of the
  Connect dialog: the Windows dialog that opens a file, and a file opened in each build of Power BI Desktop, a
  model that loads for minutes, a file opened read-only, a file that another instance already has open, Cancel
  while the file loads, and Power BI Desktop closed while it loads the file, which leaves the Connect dialog as
  it was. `DesktopReportOpeningTests` gives the use case lists of reports as data, and the
  window tests answer `POST /files/choose` and `POST /power-bi/desktop/reports/open` in place of the host: no
  test shows the dialog or starts Power BI Desktop.
- A real release. A dry run of `.github/workflows/release.yml` skips the Azure sign-in with the federated
  credential, signing with the publisher's certificate in Azure Key Vault, and the creation of the draft
  release. After a release, check by hand that the draft has the six files, that the
  digital signature of a package names the publisher and has a timestamp, and, once the update feed is
  uploaded, that an installed 1.0.x reports the new version.
