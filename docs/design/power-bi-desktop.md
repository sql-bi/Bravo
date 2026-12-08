# Power BI Desktop

The host tells the web UI which reports are open in Power BI Desktop on this computer, and it opens Power BI
Desktop files. For each running instance of Power BI Desktop, it finds the report name and the Analysis Services
instance that holds the report's model, and it tells the web UI whether the application can connect to that model.
To open a file, the host starts Power BI Desktop through the Windows shell and waits until Power BI Desktop shows the
report of the file.

The names follow the terms that Microsoft Learn uses for a running instance of Power BI Desktop and its report
([Power BI Desktop Bridge](https://learn.microsoft.com/power-bi/developer/agentic/power-bi-desktop-bridge-overview)),
and the launcher follows `Launcher.OpenAsync` in .NET MAUI, which opens a file with the app that the system
associates with it
([source](https://github.com/dotnet/maui/tree/main/src/Essentials/src/Launcher)).

## How it works

`BravoApplicationBuilder` calls `AddPowerBIDesktop()`. `GET /power-bi/desktop/reports` calls
`IPowerBIDesktopReportSource.GetReports`, and `POST /power-bi/desktop/reports/open` calls
`IPowerBIDesktopLauncher.OpenFileAsync`. The web UI reads the list every 10 seconds while it shows it. To open a
file, it first lets the user choose one with `POST /files/choose` ([main window](main-window.md#file-picker)) and
then passes the path to the second route.

| Type | Project | Description |
| --- | --- | --- |
| `PowerBIDesktopReport`, `DesktopReportConnectionMode` | `Bravo.Core` | The report of a running instance, and whether the application can connect to its model |
| `IPowerBIDesktopReportSource` | `Bravo.Core` | Gets the reports of the running instances |
| `IPowerBIDesktopLauncher` | `Bravo.Core` | Opens a Power BI Desktop file and waits for its report |
| `PowerBIDesktopFile` | `Bravo.Core` | The rule for the path of a file that the application opens |
| `PowerBIDesktopInstance` | `Bravo.Platform.Windows` | A running instance: its process, report name, Analysis Services process, and endpoint. `GetInstances` finds them, also for the [model connections](model-connections.md) |
| `PowerBIDesktopReportSource` | `Bravo.Platform.Windows` | Connects to the Analysis Services instance of each running instance |
| `PowerBIDesktopLauncher` | `Bravo.Platform.Windows` | Starts the file through the Windows shell and waits for its report |
| `PowerBIDesktopServiceCollectionExtensions` | `Bravo.Desktop` | `AddPowerBIDesktop` |
| `PowerBIDesktopEndpoints`, `DesktopReportDetails`, `OpenDesktopReportRequest`, `OpenedDesktopReport` | `Bravo.Api` | `GET /power-bi/desktop/reports` and `POST /power-bi/desktop/reports/open` |

### Instances

`PowerBIDesktopInstance.GetInstances` reads the processes, the TCP listeners, and the window titles again at every
call, and it connects to nothing.

- **Process.** An instance is a `PBIDesktop` process in the application's Windows session.
  `Process.GetProcessesByName` reads the session of every process from one system snapshot and opens no process, so
  the list also includes a Power BI Desktop that runs elevated. On a Remote Desktop Session Host, the instances of
  other users run in other sessions and aren't listed.
- **Analysis Services instance.** Power BI Desktop starts an Analysis Services instance, `msmdsrv.exe`, as its
  child process, also for a report with a live connection. A Toolhelp snapshot gives the parent process ID of every
  process without opening any
  ([Microsoft Learn](https://learn.microsoft.com/windows/win32/procthread/process-handles-and-identifiers)). If
  Power BI Desktop has more than one such child, it's unknown which one holds the model, and the instance has none.
- **Endpoint.** `GetExtendedTcpTable` with `TCP_TABLE_OWNER_PID_LISTENER` lists the IPv4 and IPv6 listeners and the
  process that owns each one. The host doesn't read the state of a listener, because some Windows builds report a
  listening socket in another state ([dotnet/runtime#136672](https://github.com/dotnet/runtime/issues/136672)). Only
  loopback listeners count. If the Analysis Services instance listens on more than one, the host prefers an IPv4
  endpoint, then the lowest port.
- **Report name.** The report name comes from the title of the main window, which is the first top-level window of
  the process, in Z order, that is visible, has no owner, and has a title. `Process.MainWindowTitle` isn't used
  because it stops at the first visible window without an owner even if that window has no title. `GetWindowText`
  reads the stored title of another process's window without sending it a message, so a Power BI Desktop that
  doesn't respond can't block the list
  ([Microsoft Learn](https://learn.microsoft.com/windows/win32/api/winuser/nf-winuser-getwindowtextw#remarks)).

When saving to OneDrive and SharePoint is on, the title is the report name alone. Otherwise the report name is
followed by a separator, which depends on the language, and the product name. The host removes one of these
suffixes when it ends the title:

| Suffix | Separator |
| --- | --- |
| `" - Power BI Desktop"` | Hyphen-minus between spaces |
| `" \u2013 Power BI Desktop"` | En dash between spaces |
| `" \u2014 Power BI Desktop"` | Em dash between spaces |
| `"\u2013Power BI Desktop"` | En dash without spaces |
| `"\u00A0\u2014 Power BI Desktop"` | No-break space and em dash |

The edition of Power BI Desktop for Power BI Report Server follows the product name with its release, such as
`Power BI Desktop (September 2025)`
([Microsoft Learn](https://learn.microsoft.com/power-bi/report-server/install-powerbi-desktop#verify-youre-using-the-correct-version)),
so a suffix can also be followed by a part in parentheses. A title without a suffix is the report name.

### Reports and connection modes

`PowerBIDesktopReportSource.GetReports` gets the instances and gives each one the first connection mode that
applies, in the order in which a starting instance gets each part:

| Connection mode | When |
| --- | --- |
| `UnsupportedProcessNotReady` | Power BI Desktop has no main window with a title yet. The report has no name |
| `UnsupportedAnalysisServicesProcessNotFound` | Power BI Desktop has no Analysis Services instance yet |
| `UnsupportedAnalysisServicesConnectionNotFound` | The Analysis Services instance doesn't listen yet |
| `UnsupportedConnectionException` | The connection to the Analysis Services instance failed |
| `UnsupportedAnalysisServicesCompatibilityMode` | The Analysis Services instance isn't in Power BI compatibility mode |
| `UnsupportedDatabaseCollectionEmpty` | The Analysis Services instance has no database. A report with a live connection is in this mode, because its model is on another server |
| `UnsupportedDatabaseCollectionUnexpectedCount` | The Analysis Services instance has more than one database |
| `Supported` | The Analysis Services instance has one database |

To find the last four modes, the host connects to the Analysis Services instance with the Tabular Object Model,
with the user's Windows identity and a connect timeout of one second, and reads its compatibility mode and its
databases. It connects to an IPv4 endpoint by its address, not by `localhost`. The name `localhost` resolves to `::1`
first, and if the instance doesn't listen on `::1`, Windows takes about two seconds to refuse that connection,
which exceeds the timeout. `PowerBIDesktopInstance.GetDataSource` applies this rule and `GetServerName` builds the
server name, and [model connections](model-connections.md) use both. The host connects to all the instances at the
same time, so an instance that doesn't respond delays the list by one timeout.

A supported report has the server name `localhost:<port>`, the form that Microsoft Learn uses to connect to the
model of Power BI Desktop
([Microsoft Learn](https://learn.microsoft.com/power-bi/guidance/monitor-report-performance#use-sql-server-profiler)),
and the name of its database.

A failed connection is logged at the `Information` level with the process ID and the port, and only when it starts.
An instance that loads a large model doesn't respond for minutes, and the list is read every 10 seconds while the
web UI shows it and every second while a file opens. A warning would also go to the Windows Event Log.

### Opening a file

`PowerBIDesktopLauncher.OpenFileAsync` does the following:

1. It checks that the path is fully qualified and has the `.pbix` extension, although the route has already
   checked it, because the Windows shell opens whatever a path specifies, including a program. It checks that the
   file exists. `File.Exists` also returns false for a directory, which the shell would open in File Explorer.
2. It lists the reports, so that it knows which instances were already running. If the list fails, the request ends
   with the `DesktopReportsListFailed` error, and nothing is opened.
3. It starts the file with `Process.Start` and `UseShellExecute`, which opens the file with the program that
   Windows associates with `.pbix` files. It doesn't use the process that `Process.Start` returns, because
   `ShellExecuteEx` doesn't always return one
   ([Microsoft Learn](https://learn.microsoft.com/windows/win32/api/shellapi/ns-shellapi-shellexecuteinfow)).
4. Every second, for up to five minutes, it lists the reports again and looks only at instances that weren't
   running before:
   - The report of the file is a report whose name is the file name without its extension, or that name followed by
     a space and a square bracket, which is how Power BI Desktop marks a file that it opened read-only. The case is
     ignored. A name that only begins with the file name, such as `Sales Q1` for `Sales.pbix`, belongs to another
     file.
   - A report whose Analysis Services instance isn't found, doesn't listen, or doesn't respond is still loading,
     for example a large model, so the launcher waits.
   - A supported report is returned. A report in another mode, such as `UnsupportedDatabaseCollectionEmpty`, is
     returned only if two consecutive reads give the same report, because an instance reports that mode until it
     attaches the model. A report with a live connection stays in that mode.
   - If every new instance that could still show the report has closed, the launcher returns no report. An instance
     can show the report while it has no title or the title of the file. Closing Power BI Desktop while it loads the
     file is how the user stops opening it, so this isn't an error.
   - If the list fails, the launcher reads it again at the next poll.
5. After five minutes, the request ends with the `DesktopReportOpenTimedOut` error. If the last read of the list
   failed, its error is the inner exception, which the log record shows.

Aborting the request stops the wait. Power BI Desktop goes on loading the file.

### Errors

| Error code | Route | Cause |
| --- | --- | --- |
| `DesktopReportsListFailed` | Both | Windows couldn't list the processes or the TCP listeners. For the second route, only before the file is opened |
| `DesktopReportOpenFailed` | Open | The file doesn't exist, or Windows couldn't start the program that opens it |
| `DesktopReportOpenTimedOut` | Open | Power BI Desktop didn't show the report within five minutes |

A path that isn't the fully qualified path of a `.pbix` file is a validation error with status 400.

## Rules

- Never rename a member of `DesktopReportConnectionMode`. The web UI shows its own message for each member name.
- Turn a failure of Windows to list the processes or the TCP listeners into `DesktopReportsListFailed`. The web UI
  reads the list every 10 seconds, and an unexpected exception would be an error and a telemetry item every time.
  `Process.GetProcessesByName` reports a failed snapshot as an `InvalidOperationException` whose inner exception is
  a `Win32Exception`.
- Read the TCP listeners with `TCP_TABLE_OWNER_PID_LISTENER`, and don't filter them by state.
- Connect to an IPv4 endpoint by its address, and keep the connect timeout. Without it, the Analysis Services client
  library waits without limit for an instance that accepts the connection and then doesn't respond.
- Read the title of another process's window with `GetWindowText`. Never send it `WM_GETTEXT`, which waits for a
  window that doesn't respond.
- Check the path immediately before the shell execute, whatever the caller has checked.
- Find the report of an opened file among the instances that weren't running before. Never use the process that
  `Process.Start` returns.

## Tests

No test starts Power BI Desktop, opens a file with its program, connects to an Analysis Services instance of Power BI
Desktop, or reads the windows of Power BI Desktop.

- `PowerBIDesktopInstanceTests` in `tests/Bravo.Platform.Windows.Tests/PowerBIDesktop` tests the matching of
  processes, listeners, and titles with data. It tests each Windows call on the test process and on what the test
  creates: a child process, loopback TCP listeners, and windows (`TestWindow`). One test runs `GetInstances` with the
  name of the test process.
- `PowerBIDesktopReportSourceTests` passes functions that stand in for the instances and for the connection. The
  only real connection goes to a loopback listener of the test that never responds.
- `PowerBIDesktopLauncherTests` passes a function that stands in for the Windows shell, substitutes the report
  source, and advances a `FakeTimeProvider`.
- `TestApi` substitutes both interfaces. If the builder doesn't register them, every request of
  `BravoApplicationApiTests` fails, because a route handler parameter that isn't a registered service is taken for
  the request body.

The tests don't cover what needs Power BI Desktop: the title separators of every language, the Report Server
edition, an elevated Power BI Desktop, and opening a file with the Microsoft Store and installer builds of Power BI
Desktop.
