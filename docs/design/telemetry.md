# Telemetry

The application sends telemetry to an Application Insights resource, so that its developers learn about the
errors that users run into. The host sends the exceptions that no code anticipated, and the web UI sends its own
usage events and errors with the Application Insights JavaScript SDK. Both send telemetry only with the user's
consent, and the host redacts personal data from everything it sends.

The host uses the classic Application Insights SDK for .NET, `Microsoft.ApplicationInsights` 2.x, with the
channel that stores unsent items on disk
([Microsoft Learn](https://learn.microsoft.com/previous-versions/azure/azure-monitor/app/classic-api)).
Microsoft retires this SDK on March 31, 2027. Its replacements can't send the items described here unchanged,
so moving to one of them is a design change, not a package update.

## How it works

`Main` creates the `TelemetrySession` right after the environment and passes it to
`BravoApplication.CreateBuilder`, and the builder calls `AddTelemetry()`.

| Type | Project | Description |
| --- | --- | --- |
| `ITelemetryClient` | `Bravo.Core` | `TrackException`, which any module calls for an exception that it didn't anticipate, and `TrackUnhandledException`, for an exception that ends the process |
| `TelemetrySession` | `Bravo.Core` | The ID of this run of the application |
| `TelemetryCommonProperties` | `Bravo.Core` | The values that every telemetry item of the run has in common |
| `TelemetryOptions` | `Bravo.Core` | The connection string and the storage directory |
| `TelemetryIdentity` | `Bravo.Core` | Computes the hashes that are sent in place of the computer name and the user name |
| `ApplicationInsightsTelemetryClient` | `Bravo.Desktop` | The `ITelemetryClient` that follows the consent and owns the pipeline. It's a hosted lifecycle service |
| `ITelemetryPipeline`, `TelemetryPipeline` | `Bravo.Desktop` | The Application Insights SDK, configured to send only the items it's given |
| `ExceptionDetailsProvider`, `ExceptionDetails`, `StackFrameInfo` | `Bravo.Desktop` | An exception and its inner exceptions in the form that is sent |
| `PersonalDataRedactor` | `Bravo.Desktop` | Redacts personal data from a message or a file path |
| `TelemetryServiceCollectionExtensions` | `Bravo.Desktop` | `AddTelemetry` |
| `TelemetryExceptionHandler` | `Bravo.Api` | Tracks the exception of a request that no use case anticipated |
| `TelemetryEndpoints`, `TelemetryDetails` | `Bravo.Api` | `GET /telemetry` |

### What the host sends

The host sends exception telemetry and nothing else. The SDK has no telemetry initializers or modules, so it
collects nothing on its own: no requests, dependencies, performance counters, or log records.

Code calls `ITelemetryClient.TrackException` for an exception that it didn't anticipate, next to the code that
logs it. `TelemetryExceptionHandler` does this for a request that fails with an exception other than a
`BravoException`, which the API answers with status 500. `UnhandledExceptionHandler` does it for the
exception of a task that nothing observed. An error that a use case anticipates isn't sent, because the
response already tells the user what happened.

For an exception that ends the process, `UnhandledExceptionHandler` calls
`ITelemetryClient.TrackUnhandledException`. It adds the custom property `ExceptionKind` set to `Unhandled`,
which tells a crash from the other exceptions, and it waits at most 3 seconds for the item to be sent, because
nothing sends it once the process has ended. The limit includes the time that the flush waits for a thread
pool thread. The method works after the host has stopped too, and a crash that isn't sent within that time may
never be sent ([crash reporting](crash-reporting.md#unhandled-exceptions)).

Queries on the Application Insights resource read the items of every released version together, so the names
and the formats of these values never change:

| Value | Content |
| --- | --- |
| `ai.user.id` | The SHA-256 hash of `<computer name>\<user name>`, as lowercase hexadecimal digits. The same user on the same computer has the same ID in every version |
| `ai.session.id` | `TelemetrySession.Id`, a new GUID for each run |
| `ai.cloud.roleInstance`, `ai.internal.nodeName` | The SHA-256 hash of the computer name. Both are set, because the SDK sends the host name in the one that is left empty |
| `ai.device.osVersion` | The Windows version, as `Environment.OSVersion` formats it |
| `ai.application.ver` | The semantic version of the build |
| `ai.operation.id` | The trace ID of the operation that failed, which is also in its [log records](logging.md#trace-ids) |
| Custom properties | `ProductName` (`Bravo`), `Version`, `Build` (the file version), `PublishMode` (`SelfContained`, `FrameworkDependent`, or `None` for a development build), `InstallScope` (`PerMachine`, `PerUser`, or `Portable` for a copy that no MSI package installed), `WebView2Version`, and, only for an exception that ended the process, `ExceptionKind` (`Unhandled`) |
| Exceptions | For each exception: the type name, the message, and the stack frames with the method, the assembly, the source file, and the line |

`ExceptionDetailsProvider` lists the exception and its inner exceptions depth first, including those of an
`AggregateException`. An `AggregateException` that wraps a single exception is replaced by that exception. The
list has at most 10 exceptions, and each one has at most 32,768 characters of stack frames. If a stack trace is
longer, the frames from both ends are kept and the middle is left out. A message is cut to 32,768 characters
after it's redacted, which is the Application Insights limit for an exception message
([Microsoft Learn](https://learn.microsoft.com/azure/azure-monitor/fundamentals/service-limits#application-insights)),
and a type, method, assembly, or file name is cut to 1,024 characters. These are the limits that the SDK
applies when it converts an exception itself
([source](https://github.com/microsoft/ApplicationInsights-dotnet/blob/2.23.0/BASE/src/Microsoft.ApplicationInsights/Extensibility/Implementation/ExceptionConverter.cs)).

### Personal data

`PersonalDataRedactor` redacts every exception message and every source file path before they go into a
telemetry item:

- The text inside a `<pii>`, `<oii>`, `<euii>`, `<eupi>`, or `<conn>` tag becomes `[REDACTED]`. Analysis
  Services and other libraries mark the sensitive parts of their messages with these tags. If a text takes
  longer than one second to scan, the whole text becomes `[REDACTED]`.
- The user profile directory, the user name, and the computer names, both the NetBIOS name and the DNS host
  name, become `%USERPROFILE%`, `%USERNAME%`, and `%COMPUTERNAME%`. Only whole words are replaced. The profile
  directory is replaced in its short (8.3) form too, which Windows uses in the `TEMP` environment variable
  when the directory name has a space.

`TelemetryPipeline` creates the telemetry item from the redacted `ExceptionDetails`, never from the
`Exception`. Given an exception, the SDK would convert it itself and send its message and its file paths as
they are.

### Consent

Telemetry is enabled if the `TelemetryEnabled` policy says so or, if the policy isn't configured, if the
`TelemetryEnabled` user setting says so
([settings and policies](settings-and-policies.md#effective-values)). The setting is on by default, or it has
the choice that the user made during installation.

`ApplicationInsightsTelemetryClient` applies the consent when the host starts and each time the user settings
change:

- When telemetry becomes enabled, the client creates a pipeline, which also sends the items that an earlier
  run stored.
- When telemetry becomes disabled, the client disposes the pipeline and deletes the storage directory.
  Nothing more is sent, including the items that were waiting. If the directory can't be deleted, the client
  deletes it before it creates the next pipeline.

The client reads the policy and the setting while it holds its lock, because the settings store can raise
`Changed` for two saves on two threads in any order. A change takes effect before `PUT /options` responds.
The client logs each state: `Telemetry is enabled` or `Telemetry is disabled`, with whether a policy set it,
or that the build has no connection string.

Telemetry is optional. If the pipeline can't be created, the client logs a warning and the application runs
without telemetry.

### Connection string

Only a release build can send telemetry to the Application Insights resource. The connection string is the
`BravoTelemetryConnectionString` property in `src/Telemetry.props`, which writes it to the assembly metadata
only if the build has `BravoReleaseBuild` set to `true`
([application host](application-host.md#build-types)). `Bravo.Desktop` and `Bravo.Setup` import the file, so the
application and the installer's custom actions send to the same resource
([installer custom actions](installer-custom-actions.md#installation-telemetry)). `AddTelemetry` reads the
metadata into `TelemetryOptions.ConnectionString`.

A development build doesn't contain the connection string, so it sends no telemetry. With
`--dev-telemetry-endpoint=<origin>`, such as `http://127.0.0.1:8097`, it sends to that endpoint with an
instrumentation key of all zeros, which belongs to no resource.

The connection string has the regional ingestion endpoint of the resource, so telemetry doesn't depend on the
global endpoints, which Microsoft has deprecated
([Microsoft Learn](https://learn.microsoft.com/azure/azure-monitor/app/connection-strings)). A firewall has to
allow that host
([Microsoft Learn](https://learn.microsoft.com/azure/azure-monitor/fundamentals/azure-monitor-network-access#outbound-traffic)).

### Sending and storage

The SDK sends each item in the background, through the process default proxy with the proxy credentials that
`ApplicationProxy.ApplyToProcess` set ([network and proxy](network-and-proxy.md#process-defaults)). An item
that can't be sent is stored in the `Telemetry` directory in the data directory, and the next pipeline with
the same directory sends it. With its default settings, the channel stores at most 50 MB and deletes a stored
file after two days, because the ingestion endpoint rejects older items
([source](https://github.com/microsoft/ApplicationInsights-dotnet/blob/2.23.0/BASE/src/ServerTelemetryChannel/Implementation/TransmissionStorage.cs)).

The client implements `IHostedLifecycleService`
([Microsoft Learn](https://learn.microsoft.com/dotnet/core/extensions/generic-host#ihostapplicationlifetime)).
It applies the consent in `StartingAsync`, which the host calls before it starts any hosted service, and it
flushes in `StoppedAsync`, which the host calls after every hosted service has stopped. The client therefore
sends the exceptions that hosted services track while they start and stop, wherever the builder registers
it.

On .NET, the channel stores nothing when it's disposed or when the process exits. In `StoppedAsync`, the
client therefore waits up to 3 seconds for the channel to send or store its items. The 3 seconds are the
client's own time limit, not what is left of the host shutdown timeout. The hosted services share that
timeout, and when they have used it up, the flush would otherwise be skipped. Shutdown can therefore take up
to 3 seconds longer than the host shutdown timeout, but only if items are still waiting. The client does the
same when it's disposed without being stopped, which happens when the host fails to start.

Each tracked exception starts a flush at once rather than at the channel's next interval, and the wait also
covers those flushes. A flush takes the items from the channel's buffer and hands them to the transmitter on a
thread-pool thread
([source](https://github.com/microsoft/ApplicationInsights-dotnet/blob/2.23.0/BASE/src/ServerTelemetryChannel/Implementation/TelemetryBuffer.cs)),
so a later flush can find the buffer empty while the items haven't reached the transmitter yet.

`TrackException` never throws for a failure to send. It logs a warning instead, and if the logger fails too,
the failure is ignored.

### Web UI

The web UI sends its own telemetry, directly to the ingestion endpoint. `GET /telemetry` returns what it
needs: the connection string, the user ID, the session ID, the application version, and the custom properties.
The items from the host and from the web UI therefore have the same user, session, version, and properties.
The response has no `connectionString` member if the build has no connection string, and the web UI then
sends nothing.

No endpoint in the connection string ends with a slash, because the JavaScript SDK appends its path to the
ingestion endpoint as written.

`PersonalDataRedactor.SensitiveTagNames` lists the tags that the web UI removes when the user copies an error
message, in `web/helpers/utils.ts`.

## Rules

- Call `TrackException` only for an exception that no code anticipated, next to the code that logs it. Don't
  call it for a `BravoException`.
- Don't send log records as telemetry. Log records can contain personal data
  ([logging](logging.md#rules)).
- Create a telemetry item only in `TelemetryPipeline`, from `ExceptionDetails`. Never give the SDK an
  `Exception`.
- Don't use `TelemetryConfiguration.CreateDefault()` or `TelemetryConfiguration.Active`, and don't add
  telemetry initializers or modules. They add data that the application didn't choose to send, and they read
  the connection string from an environment variable.
- Never rename a tag or a custom property, and never change the format of a value. To add a property, check
  that no released version sends the same information under another name.
- Never send the computer name or the user name. Set both the role instance and the node name.
- Keep the connection string out of every build that isn't a release build. Keep it in `src/Telemetry.props`
  only, and don't remove the condition on its assembly metadata.
- Never log the connection string, and never put it in a test's assertion message.
- Don't end an endpoint in the connection string with a slash.
- Apply the consent and flush in the hosted lifecycle methods, not in `StartAsync` and `StopAsync`, which
  depend on the registration order.
- Never let telemetry stop the host from starting or make a request fail. Catch the failure, log it, and
  continue without telemetry.
- Cut every value to the limit that the SDK applies to it when it converts an exception itself. The SDK
  doesn't check the values of an item that is created from exception details.
- Don't resolve `ITelemetryClient` while the host is built. The client depends on `ApplicationPolicies`, which
  `Run()` must be the first to read ([settings and policies](settings-and-policies.md#rules)).
- When you change `PersonalDataRedactor.SensitiveTagNames`, change the list in `web/helpers/utils.ts` too.

## Tests

No test sends telemetry to a real Application Insights resource:

- The tests run a development build, which doesn't contain the connection string.
  `GetConnectionString_DevelopmentBuild_ReturnsNull` fails if it does.
- A test that uses the SDK gives it the connection string of a `TestIngestion`, which listens on the loopback
  address, accepts every item, and keeps the request bodies.
- `TestHost` rejects a telemetry connection string whose ingestion endpoint isn't a loopback address, so a
  test that builds the application can't create a pipeline to any other host.

`ApplicationInsightsTelemetryClientTests` covers the items, the redaction, the consent, and the storage, with
the real SDK. `BravoApplicationTelemetryTests` covers how the builder configures telemetry.
`ReleaseConnectionStringTests` reads the connection string from `src/Telemetry.props` and checks its endpoints
and the condition on its assembly metadata. It also checks that `Bravo.Desktop` and `Bravo.Setup` import that
file, and that no other file in `src/` contains the instrumentation key. `TelemetryIdentityTests` compares the
hashes with values that released versions sent.

`TestApi` registers a substitute for `ITelemetryClient`, test values for `TelemetryCommonProperties`, and no
connection string.

No unit test covers a release build, which is the only build that has the connection string. The package build
fails if the release build of `Bravo.dll` or of the installer's custom action library doesn't have the
`BravoTelemetryConnectionString` assembly metadata. The package tests also check that the installed application
logs "Telemetry is disabled. Set by policy: True.", which it logs only when it has the connection string
([installer](installer.md#tests)).
