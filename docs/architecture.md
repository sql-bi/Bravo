# Architecture

Cross-file facts that no single file shows. Topics: networking and the proxy, user settings, administrator
policies, diagnostics, telemetry, the update check, startup, the single instance, Power BI Desktop reports,
the Power BI service sign-in and semantic models, tabular sessions (connections to a model's Analysis Services
engine), the main window and WebView2, the HTTP API, web UI tests and build, the installer, the repository
layout, build rules, CI, and the release workflow.

## Components

Five projects under `src/`, each tested by `tests/<project>.Tests`:

- `Bravo.Core` (`net10.0`): use cases, the model, and an interface for everything a use case needs from
  outside the process. References no project.
- `Bravo.Api` (`net10.0`): the HTTP API that the web UI calls. References `Bravo.Core`.
- `Bravo.Platform.Windows` (`net10.0-windows`): implementations that call Windows and need no window, such as
  `RegistryPolicyReader`. References `Bravo.Core`.
- `Bravo.Desktop` (`net10.0-windows`): `Bravo.exe`, with the main window, WebView2, the dialogs, and the only
  composition root. References the other three.
- `Bravo.Setup` (`net462`): the MSI custom action library. References no project, and none references it.

Dependency rules:

- A project references only the projects listed above. `ProjectReferenceRule`
  (`tests/Bravo.Architecture.Tests`) fails on a reference missing from `ProductionProjects.AllowedReferences`.
- `Bravo.Core` and `Bravo.Api` call no Windows-only API. The build reports such a call as CA1416, and the
  `build-and-test-linux` job builds and tests both on Linux. Windows-specific code gets an interface in
  `Bravo.Core` and an implementation in `Bravo.Platform.Windows`, or in `Bravo.Desktop` if it needs the main
  window or the UI thread. Rejected: one Windows-specific target framework for all projects with run-time
  platform checks, because the compiler would no longer keep Windows APIs out of `Bravo.Core`.
- No static mutable state: state belongs to a service that the dependency injection container creates.
  `StaticMutableStateRule` fails on a static field whose value can change.

## Invariants

- HTTP clients come from `IHttpClientFactory`; no component creates an `HttpClient` or `HttpMessageHandler`.
  `AddNetwork` (`src/Bravo.Desktop/Network/NetworkServiceCollectionExtensions.cs`) gives every factory client
  the handler with the configured proxy, the proxy credentials, and the `NetworkFailure` error codes. A client
  created elsewhere has none of the three. Not tool-enforced.
- A component that sets an `HttpClient` time-out reports the time-out itself, with `NetworkFailure.TimedOut`,
  as `HttpReleaseFeed` does. `HttpClient` cancels a timed-out request, and `NetworkFailureHandler` cannot tell
  that from the caller's cancellation, so the handler gives a time-out no code. The Microsoft Authentication
  Library (MSAL) uses a factory client and reports the time-out as `request_timeout`, which `MsalErrorMapper`
  maps to the same error code. `MsalSignInClientTests` pins both.
- No code validates a server certificate or turns validation off. .NET validates against the Windows
  certificate stores, and the application keeps no certificate list. An untrusted certificate produces
  `SecureConnectionFailed`. Not tool-enforced.
- The web UI calls one server outside the machine: its telemetry endpoint. `WebViewProxy` computes the webview
  proxy for that address only, and gives the user's credentials only to the proxy server on the way to it. A
  second server needs a `WebViewProxy` change first.
- Only `src/Bravo.Desktop/WebView/` references `Microsoft.Web.WebView2`. `MainWindow` and the rest of the host
  use `WebViewHost`, so replacing the browser engine means rewriting that folder. Not tool-enforced. Rejected:
  an engine-neutral interface, which has no second implementation to shape it.
- Code opens web pages only through `IBrowserLauncher`; nothing else starts a process with a URL.
  `DefaultBrowserLauncher.Open` rejects a URL outside `TrustedSites`; the web UI opens links and update
  downloads through `POST /browser/open`. `DefaultBrowserLauncher.OpenSignInPage` rejects a URL outside
  `EntraSignInSites`, and no route calls it. The Microsoft Entra ID sign-in pages are not trusted sites, so a
  link in a model's text cannot open a sign-in or consent page. Not tool-enforced.
- Code opens Power BI Desktop files only through `IDesktopFileLauncher`. `DesktopFileLauncher` rejects a path
  that fails `DesktopFilePath.IsValid` or is not an existing file. Only `DefaultBrowserLauncher` and
  `DesktopFileLauncher` start a process with `UseShellExecute`. The web UI gets the path from
  `POST /files/choose` and opens it with `POST /power-bi/desktop/reports/open`. Not tool-enforced.
- A use case connects to an Analysis Services engine only through `ITabularSessionFactory`, and the host
  connects only to a server that it knows from a source other than the request:
  - Power BI Desktop report: the engine of an instance running at that moment, or a server that an
    activation request named (`ActivatedServers`, filled by `ActivationPump`).
    `DesktopReportDataSource.Resolve` holds the rule and its reason; `DesktopReportDataSourceTests` pins it.
  - Power BI semantic model: the XMLA endpoint of its workspace on the signed-in account's cluster, or its
    live-connection server, as the service lists them for that account. A request identifies the model by ID
    only (`SemanticModelTarget`), and `SemanticModelConnection.Create` builds the connection from the list;
    `SemanticModelConnectionTests` pins it. The access token is set on the connection (`TabularAccessToken`)
    and is never part of a connection string.
  - The report list connects only to engines that the host itself finds (`DesktopEngineProbe`).

  Nothing enforces that no other code connects.
- The host signs the Power BI account in and is the only holder of the session while it runs
  (`ServiceSessionStore`). `ServiceSignIn` in `Bravo.Core` makes the sign-in decisions, and only
  `src/Bravo.Platform.Windows/PowerBI/Service/Entra` references MSAL. A request identifies an environment or a
  semantic model by name or ID and never describes one. The authority, the client ID, the addresses that
  receive the access token, and a model's server come from the Power BI service: the host reads them again
  instead of taking them from a request. No route returns them or a token. Only
  `POST /power-bi/service/account/sign-in` shows a window. Every other route returns `SignInRequired` when no
  account is signed in, and the web UI prompts for sign-in in one place, `Host.callWithSignIn`. The exception
  that MSAL throws for a sign-in request is never an inner exception and never logged: its message contains
  the Microsoft Entra ID response, which names the account. Not tool-enforced.
- A network test under `tests/` never reaches a server outside the machine, resolves a name through DNS, or
  depends on the proxy its machine has when the test starts. Its proxy is `TestProxy`, a loopback proxy that
  answers every request itself. The test sets it in the application settings or in the `HTTP_PROXY` variable
  of the executable it starts. On a GitHub Actions runner only, `BravoSystemProxyTests` sets it in the Windows
  Internet settings and restores what it found. Test addresses end in `bravo.test`, which only that proxy
  answers. `BravoExecutable` removes the test environment's proxy variables from every process it starts. The
  window tests under `web/window-tests/` follow the same rule with their own loopback servers
  (`UpdateFeedServer`, `TestProxyServer`, `TestIngestion`), and `start.spec.ts` fails if the web UI sends a
  startup request to an origin other than its own or the host API.
- A policy is never written to the user settings, and `/options` never returns one. Both hold only what the
  user chose, so that choice applies again when an administrator removes the policy. A policy is applied where
  its setting is used. In the host, a component that a policy controls depends on `ApplicationPolicies`, as
  `UpdateCheck` and `HostExceptionTelemetry` do, and `TelemetryConsent.Of` combines the policy with the user
  setting. In the web UI, `OptionsController.getOption` returns the policy value when one is configured, and
  the options dialog disables the option. Microsoft recommends the same separation for
  [policy-aware settings](https://learn.microsoft.com/windows/apps/get-started/line-of-business/policy-aware-settings).
  The window test `policies.spec.ts` checks that saving while policies are configured keeps the user's values
  in the settings file. Nothing enforces the rest.
- No test under `tests/` or `web/window-tests/` touches the installed application's state, except on a GitHub
  Actions runner:
  - Settings and policies: tests run a development build, which has its own data folder and reads no policy
    key unless its command line names one (`DataFolder.For`, `PolicyKeys.For`). A test that starts the
    application passes a temporary data folder with `--dev-data-folder`. A test that needs policies writes
    them to its own key under `HKEY_CURRENT_USER\Software\Bravo.Tests` and deletes the key afterwards
    (`TemporaryRegistryKey`, `web/window-tests/policy-key.ts`).
  - Runner only: `RegistryPolicyReaderTests.Read_ApplicationKeys_ReadsTheComputerThenTheUserValueByValue`
    writes the real policy keys (`HostedRunner.SkipElsewhere`). The package tests,
    `installer/tests/Test-Packages.ps1`, install the release packages, write the computer policy key, and
    write to the real data folder. One `HostLogTests` test writes to the Windows Event Log. `BravoCrashTests`
    crashes a process, and each crash leaves a Windows Error Reporting report. The window tests write a
    WebView2 machine policy, `AdditionalBrowserArguments` for `Bravo.exe`
    (`web/window-tests/webview-settings.ts`), because runner processes are elevated; an elevated run
    elsewhere fails.
  - Telemetry: no test sends to an Application Insights resource. A development build has no connection
    string unless `--dev-telemetry-endpoint` names an endpoint (`TelemetryOptions.For`), which in a test is on
    the loopback address (`TestIngestion`). The package tests disable telemetry before they install a release
    build, with `INSTALLERTELEMETRYENABLED=0` and the `TelemetryEnabled` policy.
  - Update feed: no test reads the published feed. A development build has no feed unless `--dev-update-feed`
    names one (`AddUpdates`), and a test names a feed that it serves itself.
  - Single instance: no test uses the installed application's single-instance names. A test creates its own
    (`TestInstance.CreateNames`, `OwnedInstance`), and a test that starts `Bravo.exe` starts a development
    build, which has a different `BuildIdentity.ApplicationId`.
- The log never contains the API token, a password or other credentials, a request body or headers, or a URL
  query string. Two choices keep them out: libraries log from `Warning` up, because at `Information` ASP.NET
  Core and `HttpClient` log every request with its URL (`HostLog.Configure`); and `BravoExceptionHandler` logs
  a request path without its query string. New logging code must keep them out too.
  `DesktopHostApiTests.Log_SecretsThatRequestsCarry_AreNeverRecorded` sends a marker value as a bearer token,
  in a query string, and as a proxy password, and finds it in no log record. Personal names stay in the log,
  which can contain a user profile path: `PersonalNames` is applied only to the crash report and to the
  exceptions that the host sends as telemetry.
- No code uploads a log file or a crash report. Telemetry, when a policy or the user allows it, sends
  exceptions and never a file. The crash reporter (`CrashReportSubmission`) sends the exception of a crash;
  the crashing process never does. The host sends an exception only where code calls
  `IExceptionTelemetry.Track`. No logging provider forwards log records to Application Insights: it would need
  rules against duplicate items and against a loop on its own records.
- Code that logs outside an HTTP request starts its own `Activity` and stops it when the work ends, as
  `Program.Main`, `HandOverListener`, `FileUserSettingsStore.Read` and `WebViewHost` do. `HostLogger` takes a
  record's trace ID from `Activity.Current`: without an `Activity` the record has none, and an `Activity` left
  current gives its trace ID to unrelated later records. During a request the `Activity` is ASP.NET Core's,
  and its trace ID is the `traceId` of a problem details response, so the trace ID that a user reports with
  an error finds that request's log records. Not tool-enforced.

## Guarantees toward the outside

- Proxy credentials entered in 1.0.x are found after the upgrade. They are one generic credential in Windows
  Credential Manager, named `Bravo for Power BI/proxy`: the user name as text (`domain\user` for a domain
  user) and the password as UTF-16 characters without a terminator. `WindowsProxyCredentialStoreTests` pins
  the format, on a GitHub Actions runner only. No test pins the name.
- Settings saved by 1.0.x are read after the upgrade, and a 1.0.x that runs later, as a portable copy or
  after a downgrade, reads the settings that 1.1.0 saved. Both versions read and write
  `%LOCALAPPDATA%\Bravo\usersettings.json` in the 1.0.x JSON format: the same member names, enums as numbers,
  UTF-8 without a byte order mark. 1.1.0 writes back members that it does not know, such as `updateChannel`.
  Pinned by `DataFolderTests` and `BuildIdentityTests` (folder),
  `DesktopHostTests.Build_SettingsOfTheUser_AreTheFileOf1014InTheDataFolder` (file name),
  `UserSettingsDocumentTests` and `FileUserSettingsStoreTests` (format, read and written), and
  `web/window-tests/settings.spec.ts` (running application). The two format test classes use `Release1014`:
  two files as 1.0.14 writes them, and a reader with the 1.0.14 types and serializer options. No test reads
  a file written by an installed 1.0.14: `installer/tests/Test-Packages.ps1` only checks that an upgrade
  leaves its own file unchanged.
- Policies deployed for 1.0.x apply to 1.1.0 without a new deployment. They are registry values under
  `Software\Policies\SQLBI\Bravo\OptionSettings`, read value by value in `HKEY_LOCAL_MACHINE` and then in
  `HKEY_CURRENT_USER`, with the 1.0.x value names, types and values (`RegistryPolicyReader`). Pinned by
  `PolicyKeysTests` (key path in both hives) and `RegistryPolicyReaderTests` (value names, types, values and
  precedence). Reading the real keys is tested only on a GitHub Actions runner, by one
  `RegistryPolicyReaderTests` test and by `installer/tests/Test-Packages.ps1`.
- Administrators import the administrative templates `policies/bravo.admx` and `policies/sqlbi.admx`, with
  strings in `policies/en-US/`. They define the five policies of the 1.0.x templates with the same key, value
  names and values, so a policy configured with the 1.0.x templates is the same policy here. `UpdateChannel`
  stays, marked obsolete, although the application no longer reads it: an administrator who configured it
  can still find it and set it to Not Configured. Pinned by `PolicyTemplateTests`. A new template revision
  has a cost for Intune administrators: importing a changed ADMX file with the same namespace fails until
  they delete the profiles that use the old file, and the old file itself
  ([Microsoft](https://learn.microsoft.com/intune/device-configuration/settings-catalog/import-custom-admx-templates)).
- Users and support staff read a run's diagnostics in the log folder, `Logs` in the data folder
  (`%LOCALAPPDATA%\Bravo\Logs` for the installed application).
  - Log file: `Bravo-<start>-<process ID>.log`, where `<start>` is the run's UTC start time as
    `yyyyMMdd-HHmmss`. UTF-8 text without a byte order mark, CRLF line endings. A log record is the line
    `<UTC time> <level> <trace ID or -> <category>[<event ID>] <message>`, followed by the remaining lines of
    its message and by its exception, each indented four spaces. Pinned by `RunFilesTests` and `LogFileTests`
    (name), `HostLogTests` (folder) and `LogFileLineTests` (line). No test pins the encoding.
  - Crash report: the name of the run's log file with the extension `.crash.json`. JSON with a `format`
    number, currently 2, which increases when a reader of the earlier format would misread a report.
    `CrashReportFileTests` pins the name, the member names of format 2, and reading a format 1 report.
  - Windows Event Log: warnings and errors also go to the Application log, under the event source
    `.NET Runtime` with event ID 1000, where an organization can collect them with its own tools. Pinned by
    one `HostLogTests` test, on a GitHub Actions runner only.
- Queries on the 1.0.x Application Insights resource read the telemetry of all versions together. 1.1.0 sends
  to that resource (`ReleaseTelemetry`) with the 1.0.x names and values: the user ID, the custom properties,
  the installer events `Install` and `Uninstall`, and the web UI's event, page view and metric names. Pinned
  by `TelemetryIdentityTests`, `TelemetryContextTests` and `InstallationTelemetryTests`. No test pins the
  resource, or the web UI names, which are literals at the call sites of `Telemetry`
  (`web/controllers/telemetry.ts`).
- Telemetry is sent only with consent. The `TelemetryEnabled` policy decides when it is configured; otherwise
  the user setting does, and a change to it applies while the application runs. With the setting off and no
  policy, the crash reporter sends a crash only when the user clicks Send. The installer events follow only
  the choice made in the installer. Pinned by `TelemetryConsentTests`, `HostExceptionTelemetryTests`,
  `CrashReportSubmissionTests`, `InstallationTelemetryTests` and `web/window-tests/telemetry.spec.ts`.
- An exception sent by the host or the crash reporter never contains the computer name, the user name, the
  user profile path, or the text inside a sensitive tag such as `<pii>`. Pinned for the host by
  `HostExceptionTelemetryTests`: `Track_PersonalAndSensitiveTexts_NeverLeaveTheComputer` and
  `Track_AnyException_NamesTheComputerByItsHashOnly`.
- An installed 1.1.0 finds its update as an installed 1.0.x does: at the same feed URL, in the feed members
  `version`, `download` and `changelog`, and under the file name that it derives from `download` for its own
  kind of copy. A release must therefore keep the URL, the three members and its six file names while
  installed copies of either version exist. `version` is the four-part file version, which an installed copy
  compares with its own: each release needs a higher file version than every earlier release, including its
  own previews. Pinned by `UpdatesServiceCollectionExtensionsTests` (URL), `ReleaseFeedDocumentTests`
  (members), `UpdateFileTests` (names) and, for what a release writes, `release/tests/Test-Release.ps1`. No
  test compares the file versions of two releases.
- The branch protection of `main` requires the status check `build-and-test`, a job ID in
  `.github/workflows/ci.yml`. The job keeps its ID and gets neither a `name` nor a matrix, so the check name
  stays the same. No test pins it.
- All releases from 1.1.0 on form a single instance per user and Windows session: a process of one release
  hands its activation request over to a running instance of another. A release must therefore keep
  `BuildIdentity.ReleaseApplicationId`, the mutex and pipe names of `InstanceNames`, the `HandOverFrame`
  header and the `ActivationPayload` JSON payload. An incompatible change increments `HandOverFrame.Version`,
  and the owner rejects a version that it does not support. Pinned by `BuildIdentityTests` (identifier),
  `InstanceNamesTests` (names), `ActivationPayloadTests` (payload) and
  `HandOverListenerTests.RunAsync_RequestOfAnotherProtocolVersion_RefusesIt`. No test pins the header bytes
  or the `HandOverReply` values.
- An MSI package upgrades a running application without restarting Windows, because the application closes
  when Restart Manager asks: it returns `TRUE` for `WM_QUERYENDSESSION` and exits with code 0 after
  `WM_ENDSESSION`. No application code handles the two messages: Windows Forms does, and closes the main
  window. A `FormClosing` handler that cancels the close or waits for the user would break a silent upgrade.
  Pinned by `BravoProcessTests.EndSession_AskedAsRestartManagerAsks_IsAllowedAndEndsTheProcessWithSuccess`
  and, with real packages, by `Test-InstallUpgradeRemove` in `installer/tests/Test-Packages.ps1`, which
  silently installs another build while the application runs.
- An installed 1.0.x, and a deployment written for the 1.0.x MSI packages, work with the 1.1.0 packages.
  1.1.0 replaces an installed 1.0.x through a Windows Installer major upgrade, so it ships as MSI packages
  with the 1.0.x UpgradeCode. Besides the release file names of the update feed guarantee above, the packages
  keep from 1.0.x: the product names; the default installation folders; the public properties and their
  command-line values (`INSTALLFOLDER`, `DESKTOPSHORTCUTENABLED`, `PROGRAMMENUSHORTCUTENABLED`,
  `INSTALLERTELEMETRYENABLED`, `APPLICATIONTELEMETRYENABLED`, `TELEMETRYUSERID`); the registry key
  `Software\SQLBI\Bravo` and its value names; and the `name` and `arguments` of the Power BI Desktop external
  tool registration. The values are in `installer/Package.wxs` and `ExternalToolRegistration`. Pinned by
  `installer/tests/Test-Packages.ps1`, on a GitHub Actions runner only: it upgrades an installed 1.0.14, per
  machine and per user (`Test-UpgradeFromPrevious`), passes one command line to 1.0.14 and to 1.1.0 and
  compares the results (`Test-PublicProperties`, per machine only), and checks every name after each
  installation (`Assert-Installed`). `ExternalToolRegistrationTests` pins the registration. No test installs
  with `INSTALLERTELEMETRYENABLED=1`.

## Choices

- The repository is laid out by toolchain. A component with its own toolchain gets a top-level folder, like
  `web/` and `installer/`; a .NET project goes under `src/`, its tests under `tests/`. Rejected: one folder
  per component with sources and tests inside, which leaves shared .NET code without a place; tests next to
  the code under `src/`, where the test build rules (`tests/Directory.Build.props`) would need conditions on
  project names.
- A code rule that a tool can check is enforced by the build or by a test, with no baseline and no exception
  list: coding agents write the code, and a rule that only a document states gets broken. A rule that no
  analyzer covers is an architecture test (`tests/Bravo.Architecture.Tests`). Rejected: third-party analyzer
  packages, whose rules overlap the .NET SDK analyzers; an architecture test library, instead of tests that
  read the assemblies with reflection.
- A sign-in uses the Windows authentication broker and, within the same request, falls back to the system
  browser when the broker fails before Microsoft Entra ID responds. With the
  `UseSystemBrowserForAuthentication` option or policy it uses the browser only (`SignInMethodSelector`). The
  web UI stores the last account and requests a silent sign-in at every start. Tokens are cached in
  `entra-token-cache.bin` in the data folder, encrypted by Windows for the user. This is not the 1.0.x cache
  file, which has a different format, so a user signs in once after the upgrade. The semantic model list
  comes from the two requests that 1.0.x sends to the service, behind `ISemanticModelSource`. Rejected: the
  Power BI REST API as the source of the list, which needs an application registration for the product and
  lists different models than 1.0.x.
- One `ProxySelection` is created from the proxy settings when the host starts, and only it turns those
  settings into a proxy. It reaches connections in three ways: the handler of every `IHttpClientFactory`
  client; the process default proxy, `HttpClient.DefaultProxy`, for a client that the host does not create,
  such as a library's, which `DesktopHost.Run` and the crash reporter set before any request; and the
  webview's browser arguments (`WebViewProxy`). So the proxy does not change while the application runs: a
  change to the proxy options applies at the next start, as the options tell the user. The Analysis Services
  client library uses the second: `TabularSessionFactoryProxyTests` sets the default proxy of its test
  process and finds the library's request at the test proxy. The same call, `ProxySelection.ApplyToProcess`,
  sets `DistributedContextPropagator.Current` to a propagator that writes no header, so a library's client
  does not send the host's trace ID in a `traceparent` header, just as the `IHttpClientFactory` handlers do
  not. A client reads that setting when it is created, so the call comes before any such client exists; the
  same test finds no `traceparent` in the library's request. Rejected: a proxy that changes while the
  application runs. It would replace the handlers under in-flight requests, and a library's own client,
  which takes the default proxy at its first request and keeps it, would not follow.
- 1.1.0 reads and writes the 1.0.x settings file in place and in its format, instead of migrating to a new
  file or format. A 1.0.x can run after 1.1.0 for the same user, as a portable copy or after a downgrade, and
  must find current settings that it can read. The resulting constraints are in the comments of
  `UserSettingsDocument`: enums as numbers, no format version, unknown members written back. Rejected: a new
  versioned file, migrated once, because the two files drift apart and a downgrade loses the changes made
  after the migration; a new format in the same file, because 1.0.x could not read it.
- Policies are read once per process, before anything uses them, and do not change while the process runs.
  `Program.Main` reads them before it builds the host, which registers them as one immutable
  `ApplicationPolicies` singleton. The web UI reads `GET /policies` once, at startup. The crash reporter, a
  separate process, reads them itself in `CrashReportSubmission`. A policy change therefore takes effect at
  the next start. A policy key that exists but cannot be read stops the start with
  `ExitCode.PoliciesUnreadable` instead of counting as not configured: an administrator's restriction would
  otherwise disappear without notice. Rejected: following policy changes while the application runs, which
  needs a registry change notification, a host event and a reload of the web UI.
- An unhandled exception on any thread ends the process: the application never continues after one.
  `LastChanceExceptionHandling` passes the first one to `CrashReporting`, which writes the crash report and a
  critical log record, starts the crash reporter, and returns. The .NET runtime then terminates the process
  as for any unhandled exception. The exception of a failed `BackgroundService` is rethrown to end the
  process the same way (`DesktopHost.ThrowIfAServiceFailed`). Three failures are logged and do not end the
  process: an unobserved task exception, an unexpected exception in a request (status 500), and a WebView2
  process failure that `WebViewFailurePolicy` recovers from. The crash reporter is a second process of the
  same executable, started with `--crash-report <path>` (`CrashReporter`), because the UI thread or WebView2
  of the crashed process may be broken. Rejected: a dialog in the crashing process, as in 1.0.x, whose modal
  message loop runs the event handlers of the broken window and keeps the runtime from terminating the
  process until the user closes it; a separate reporter executable, one more file to sign and install for
  nothing that a mode of `Bravo.exe` cannot do; memory dumps and Windows Error Reporting settings, because a
  dump holds personal data and those settings need an administrator.
- The application reports an update and does not install it: the web UI opens the download URL in the
  default browser, and the user runs the downloaded file. Rejected: downloading, verifying and running the
  MSI package in the application, which needs progress reporting and temporary files and still shows an
  elevation prompt for a per-machine installation; a silent background update, which needs an elevated
  service for a per-machine installation and takes control of the installed version away from
  administrators.
- The web UI is the same page in the main window and in a browser, with no code path specific to either.
  Whoever serves the page defines `window.bravoHost`, a frozen object with the API base URL (`address`) and
  token (`token`), before any page script runs: `PageConnectionScript` through WebView2,
  `web/dev-server.mjs` for a browser. `start` in `web/main.ts` reads it, and everything else goes through
  the HTTP API. In the main window, WebView2 serves the page from the `wwwroot` folder under the virtual host
  name `bravo.invalid` (`PageAddress`): the origin is constant, so `localStorage` survives a restart.
  `WebViewHostTests` pins the object in WebView2; no test pins the development server's. Rejected: the page
  served by the API at `http://127.0.0.1:<port>`, an origin that changes with the port, which Windows assigns
  at every start; WebView2 web messages and host objects, which a browser does not have.
- The web UI reaches the host only through an HTTP API (`src/Bravo.Api`), which Kestrel serves on
  `127.0.0.1` in the installed application and in development alike. Two requirements need a transport that
  works outside WebView2: the web UI runs in an ordinary browser against a real host, and the published
  Visual Studio Code extension calls the host over HTTP. The extension's routes do not exist yet (backlog
  B-17), and no test pins them. No other program depends on the API: the host and the web UI ship together,
  so a route or a type changes without a version, in the commit that changes `src/Bravo.Api/openapi.json`.
  Rejected: requests intercepted in WebView2 with `WebResourceRequested` and forwarded to Kestrel over a
  named pipe, which opens no TCP port but serves neither a browser nor the extension.
- The host finds the Power BI Desktop reports on request and keeps nothing between requests:
  `GET /power-bi/desktop/reports` reads the computer's processes and TCP listeners each time, and connects to
  each instance's Analysis Services engine to read its database (`DesktopReportSource`,
  `DesktopEngineProbe`). The web UI identifies a report's document by the server name and database name from
  the list (`Doc.getId`), so a report whose engine loads another file is another document. A report listed
  without a server, such as one with a live connection, is identified by its process ID. The web UI decides
  when to ask, on its own timer (`web/controllers/pbi-desktop.ts`). The web UI also resolves an activation:
  it finds the report of the `--server` argument in the same list (`HostEvents.openReport`), so the
  `Activation` event and the hand-over payload carry no report, and `--ppid` is parsed but not used.
  Rejected: a background service that watches the processes and publishes a host event, which nothing needs
  while the web UI polls; the report resolved by the host from the parent process of the started process, as
  in 1.0.x, which the single-instance owner cannot read for a start that was handed over to it.
- One exception to the previous choice: `POST /power-bi/desktop/reports/open` reads the list in the host,
  every second within the request, until the file's report appears (`DesktopReportOpening`). The rule that
  recognizes that report is then in one place, which the route for the Visual Studio Code extension (backlog
  B-17) also needs. Rejected: a route that only starts the file and a web UI that polls the list, which puts
  the rule in the web UI and a second copy in the host for the extension.
- `src/Bravo.Platform.Windows/PowerBIDesktop/` is an independent component, as
  [AGENTS.md](../AGENTS.md#code) defines one: it references no application type outside its folder. Only
  `DesktopReportSource`, which maps its result to the `Bravo.Core` types, and the code that opens a tabular
  session (`TabularSessionFactory`, `DesktopReportDataSource`) use it. Not tool-enforced.
- `Bravo.Core` references the Analysis Services client library, and a use case reads and changes a model
  through its Tabular Object Model, on the `ITabularSession` that it opens for one operation. Only the
  library's TCP transport needs Windows, so the code that connects is in `Bravo.Platform.Windows`
  (`TabularSessionFactory`, and `DesktopEngineProbe` for the report list). A use case test gets a model
  without an engine from `InMemoryTabularSession`, whose tests also prove on the `build-and-test-linux` job
  that the library builds a model there. Rejected: the library in `Bravo.Platform.Windows` only, which moves
  every use case that reads a model out of `Bravo.Core`.
- The web UI has two kinds of tests. The Vitest unit tests (`web/tests/`) run one module in jsdom, with
  mocks in place of `main.ts` and of the host (`fetch` or the generated API client): they prove the module's
  logic, and nothing about rendering, CSS or a real request. The window tests (`web/window-tests/`) run
  Playwright against the web UI in the WebView2 control of a real `Bravo.exe`, which talks to its own host:
  they prove startup, the requests with CORS and the API token, and what the user sees. Rejected: reference
  screenshots in the repository, because browser rendering varies with the machine
  ([Playwright](https://playwright.dev/docs/test-snapshots)); window tests against the page in a browser,
  which is not the WebView2 control that ships.

## Checked by hand

No test covers these. Each group names the kind of change that calls for its checks.

- **Network**
  - A real enterprise proxy server, an organization's PAC script, and a network that inspects connections
    with its own certificate.
  - A proxy server that asks the webview for credentials with Digest, or with NTLM that the Windows user
    does not satisfy.
  - The Windows dialog box that asks for the proxy credentials: no test shows it.
- **Crash handling or the crash reporter**
  - A crash of the installed application: the crash report, the critical log record and the crash reporter
    dialog.
  - The crash reporter buttons: Send, Report on GitHub with the issue form that it opens in the browser,
    Copy details and Open folder.
  - The entry that the .NET runtime writes to the Windows Event Log when the process crashes.
- **Telemetry**
  - A release build's telemetry in the Application Insights resource: the host, web UI and installer items.
- **Update check**
  - An installed copy: the system sound, the download that opens in the default browser, and the release
    file chosen from the `installFolder` registry value that the MSI package wrote.
- **Single instance**
  - Real elevation and a real foreground window. A second start while the owner runs elevated, or the
    reverse, shows the message box of `HandOverFailure.AccessDenied`. A second start at the same elevation
    level brings the main window to the foreground. The tests replace elevation with an access control list
    that denies access, and none checks which window is in the foreground.
- **Main window theme**
  - The title bar in the dark and in the light theme. `ColorModeInteropTests` checks that Windows accepts
    the attribute and which messages `RedrawFrame` sends, not what Windows draws. Windows 10 is checked
    separately: only there `MainWindow.ApplyFrame` calls `ColorModeInterop.RedrawFrame`, and
    `TryUseDarkFrame` can fall back to the attribute of the earlier Windows 10 versions.
- **CORS policy, API token or `hostFetch`**
  - The web UI in Chrome or Edge against a development build (steps in `web/AGENTS.md`). The window tests
    load the web UI in WebView2 only, and no test loads it from the development server.
- **Web UI build tools**
  - Rendering after a change to webpack, a loader or Less: the bundle's screenshots before and after the
    change, compared with `npm run screens`. No test compares screenshots, and CI does not run the command.
  - The web UI of a release build. The window tests load the development bundle, and the package tests
    (`installer/tests/Test-Packages.ps1`) start the installed application but check only what the host
    does: no test proves that the release bundle starts.
- **MSI packages or their custom actions**
  - The MSI dialogs (`installer/Dialogs.wxs`), and an installation outside the conditions of the package
    tests, which install silently, as an administrator, on a current Windows Server: an installation on a
    Remote Desktop Session Host, one in the system context of a deployment tool, and the custom actions on
    .NET Framework 4.6.2.
- **Finding Power BI Desktop, connecting to its Analysis Services engine, or opening a file in it**
  - The reports of a real Power BI Desktop, in the Connect dialog and when Power BI Desktop starts the
    application from its External Tools ribbon: the installer build, the Microsoft Store build and the
    edition for Power BI Report Server, several instances at once, an elevated instance, an instance whose
    engine listens on one loopback address only, a report with a live connection, a report that was never
    saved, Power BI Desktop in a language other than English, and a Remote Desktop Session Host where
    another user runs Power BI Desktop. For each: the database name and the connection mode in the list, and
    a tabular session opened on its model.
  - What the tests do instead: they pass processes, sessions and TCP listeners as data to
    `PowerBIDesktopInstanceDiscovery.SelectProcesses` and `Match`, and read the real ones only as the test
    computer has them; no test starts Power BI Desktop. No test has an Analysis Services engine either:
    `DesktopEngineProbe.Classify` gets a compatibility mode and database names as data, and the tests of
    `DesktopEngineProbe.Probe` and `TabularSessionFactory` connect to loopback ports that they opened or
    closed themselves. Three tests list the reports through the real host
    (`DesktopHostApiTests.Reports_OfTheComputerOfTheTest_AreListedWithTheirProcessAndConnectionMode` and one
    test each in `web/window-tests/reports.spec.ts` and `activation.spec.ts`): on a computer where Power BI
    Desktop is open, they connect to its engine and read its database names.
  - The Browse link of the Connect dialog: the Windows dialog that opens a file, and a file opened in each
    build of Power BI Desktop, a model that loads for minutes, a file opened read-only, a file that another
    instance already has open, Cancel while the file loads, and Power BI Desktop closed while it loads the
    file, which leaves the Connect dialog as it was. `DesktopReportOpeningTests` passes report lists to
    the use case as data, and the window tests respond to `POST /files/choose` and
    `POST /power-bi/desktop/reports/open` in place of the host: no test shows the dialog or starts Power BI
    Desktop.
- **Sign-in or the requests to the Power BI service**
  - A real account, with the Windows authentication broker and with the system browser: an account that
    signs in, one with multi-factor authentication, a window that the user closes, the silent sign-in at the
    next start, the sign-out, an account with two environments, and a second start with the Power BI service
    server from a report with a live connection.
  - The semantic models that the service lists for the account, and a tabular session on a model of each
    kind: its access token, and the new one after the first has expired.
  - What the tests do instead: no test signs in or reaches the Power BI service. The `MsalSignInClient`
    tests run MSAL against a test handler in place of Microsoft Entra ID, with a test browser, and cannot
    replace the broker. The tests of the HTTP sources respond in place of the service, and the window tests
    respond to the sign-in routes in place of the host.
- **Release workflow or signing scripts**
  - A real release. A dry run of `.github/workflows/release.yml` skips the Azure sign-in with the federated
    credential, signing with the publisher's certificate in Azure Key Vault, and the creation of the draft
    release. After a release, check by hand that the draft has the six files, that a package's digital
    signature names the publisher and has a timestamp, and, once the update feed is uploaded, that an
    installed 1.0.x reports the new version.
