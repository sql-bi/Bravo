# Logging

The host logs through `ILogger`. Every log record goes to a log file for the current run and to an in-memory
buffer that the diagnostics pane of the web UI reads. In a release build, warnings and errors also go to the
Windows Event Log.

The design follows Microsoft's logger providers: the file provider that ASP.NET Core has for Azure App Service
([source](https://github.com/dotnet/aspnetcore/tree/main/src/Logging.AzureAppServices/src)), the file provider
of the Aspire CLI, which also writes one file per run
([source](https://github.com/microsoft/aspire/tree/main/src/Aspire.Cli/Diagnostics)), and the Event Log
provider in `Microsoft.Extensions.Logging.EventLog`
([Microsoft Learn](https://learn.microsoft.com/dotnet/core/extensions/logging-providers#windows-eventlog)).

## How it works

`AddApi()` sets the log levels and adds the provider that fills the log buffer, so the API has both wherever it
runs, including in `TestApi`. `BravoApplicationBuilder` adds the file provider with `Logging.AddFile(...)` and,
in a release build, the Event Log provider with `Logging.AddEventLog()`.

| Type | Project | Description |
| --- | --- | --- |
| `FileLoggerProvider`, `FileLogger` | `Bravo.Desktop` | Create the log file for the run and write each log record to it |
| `FileLoggerOptions` | `Bravo.Desktop` | The log directory, the file name prefix, the number of files to keep, and the file size limit |
| `FileLoggerExtensions` | `Bravo.Desktop` | `AddFile`, which registers the file provider |
| `MemoryLoggerProvider`, `MemoryLogger` | `Bravo.Api` | Write each log record to the log buffer |
| `LogBuffer`, `LogBufferOptions` | `Bravo.Api` | The most recent log records, numbered from 1 |
| `LogEndpoints`, `LogBatch`, `LogRecord`, `LogRecordLevel` | `Bravo.Api` | `GET /log` and its response types |

### Levels

Libraries are logged at `Warning` and above. Categories that start with `Bravo`, which are the application's
own types, are logged at `Information` and above. The levels are fixed. No setting, configuration file, or
environment variable changes them, so a log file always has the records that support needs.

The levels apply to every provider. `AddApi()` sets them because `GET /log` returns whatever is logged, and at
`Information` ASP.NET Core logs every request with its URL.

### Log file

Each run writes one file to the `Logs` directory in the data directory, which is `%LOCALAPPDATA%\Bravo\Logs`
for the installed application. The provider creates the file when the host is built, and `Run()` logs its
path in the first record.

- **Name.** `Bravo-<start time>-<process ID>.log`, where the start time is the UTC time at which the
  application started, in the format `yyyyMMdd-HHmmss`. Sorting the files by name sorts them from oldest to
  newest.
- **Format.** UTF-8 text without a byte order mark, with CRLF line endings. A log record is the line
  `<UTC time> <level> <trace ID or -> <category>[<event ID>] <message>`, followed by any other lines of the
  message and by the exception, each indented by four spaces. A line that isn't indented starts a record.
- **Retention.** The directory keeps the log files of the 10 most recent runs. When the provider creates a
  file, it deletes the oldest ones. Other files in the directory aren't counted or deleted.
- **Size.** A file is limited to 5 MiB. If a record would exceed the limit, the provider writes a notice in
  its place and closes the file, and the run continues without a log file.
- **Writes.** Every record is written to the operating system before the call that logs it returns, without a
  buffer or a background queue. The file is therefore complete even if the process crashes. The file is open
  for the entire run and other processes can read it, but only if they open it with `FileShare.ReadWrite`.
- **Failures.** An I/O error never reaches the code that logs. If the file can't be created, `Run()` logs a
  warning with the exception and the application runs without a log file. If a write fails, the provider
  closes the file, and the application logs a warning with the exception, which reaches the log buffer and
  the Event Log. Old log files that can't be listed or deleted are left for a later run.

### Log buffer

`LogBuffer` keeps the 1,000 most recent log records in memory and numbers them from 1 in the order in which
they're written. The web UI polls `GET /log?after=<number>` and gets the records with a greater number,
together with the number to pass in the next request. If the first record it gets isn't the one it asked for,
the buffer no longer has the records in between.

### Windows Event Log

A release build writes warnings and errors to the Application log, where an organization can collect them
with its own tools. A development build doesn't write to the Event Log.

The provider is used with its default settings, so the entries have the `.NET Runtime` event source and event
ID 1000. The application doesn't register its own event source, because that requires administrator rights,
which a per-user installation doesn't have. An Event Log entry has no field for a trace ID, so the
builder turns on `ActivityTrackingOptions.TraceId`, and the provider writes the trace ID to the entry text.

The provider isn't wrapped. If it fails to write an entry for a reason other than missing permissions, the
logger factory throws the exception to the code that logged the record, as it does in any .NET application
that uses this provider.

### Trace IDs

A log record has the W3C trace ID of the `Activity` that is current when the record is written. While the
host handles a request, that's the activity ASP.NET Core starts for the request, and its trace ID is also in
the `traceId` member of a problem details response. The trace ID that a user reports with an error therefore
identifies the log records of the failed request.

ASP.NET Core starts an activity for a request only if a logger is enabled for it or something listens for
activities. The logger providers satisfy that condition, so don't remove them from a host that serves the
API.

The startup log records have one trace ID. `Build()` starts the trace for the records that are written while
the host is built, and `Run()` continues it for the records that it writes before the host starts. Neither
method leaves an activity current when it returns or when the host starts. Requests and hosted services would
otherwise inherit the startup trace ID.

## Rules

- Never log the API token, a password or other credentials, a request body, request headers, or the query
  string of a URL. Keep libraries at `Warning` or above, because at `Information` ASP.NET Core and `HttpClient`
  log every request with its URL.
- Don't add a logger provider that sends log records off the machine. Log records can contain personal data,
  such as a path in the user profile.
- Start an `Activity` for work that logs outside a request, and stop it when the work ends. A record without a
  current activity has no trace ID, and an activity that stays current gives its trace ID to unrelated
  records.
- Treat the log directory, the file name pattern, and the record format as a contract. Users and support staff
  read the files, and `FileLoggerProviderTests` and `FileLoggerTests` fail if any of them changes.
- Don't change the Event Log name, the event source, or the event ID. Don't register an event source.
- Keep the file writes synchronous and unbuffered. A record that is still in a buffer when the process
  crashes is the record that explains the crash.
- Never let the file provider throw to the code that logs.

## Tests

The tests in `tests/Bravo.Desktop.Tests/Logging` create the file provider in a temporary directory with a
`FakeTimeProvider`. The tests in `tests/Bravo.Api.Tests/Logging` cover the buffer, the memory provider, and
the route. `TestApi` has the same log levels as the application, because `AddApi()` sets them.

`BravoApplicationApiTests` starts the real host and checks that a failed request is logged with the trace ID
of its response, in the file and in the buffer, and that the values a request carries as a bearer token or in
a query string are never logged. Extend `Log_SecretsInRequests_AreNeverLogged` when you add a route that
takes a secret.

Tests always build the application as a development build. A release build writes its warnings to the Event
Log on the machine that runs the test. `EventLogTests` is the only exception. It writes one real entry and
runs only on a GitHub Actions runner. `CreateBuilder_ReleaseBuild_AddsTheEventLogProviderForWarningsAndErrors`
inspects a release builder without building it.
