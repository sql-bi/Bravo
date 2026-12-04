# Design

The index of the design documents. Each module of the host has one document in this folder, which says what
the module is for, the rules it follows and how it works at a high level. This index holds what applies to
every module: the projects and their dependency rules.

A module's document is written with the module. A document that is not here yet means the module is not in
the tree yet.

## Projects

Five projects under `src/`, each tested by `tests/<project>.Tests`:

- `Bravo.Core` (`net10.0`): use cases, the model, and an interface for everything a use case needs from
  outside the process. References no project.
- `Bravo.Api` (`net10.0`): the HTTP API that the web UI calls. References `Bravo.Core`.
- `Bravo.Platform.Windows` (`net10.0-windows`): implementations that call Windows and need no window.
  References `Bravo.Core`.
- `Bravo.Desktop` (`net10.0-windows`): `Bravo.exe`, with the main form, WebView2, the dialogs, and the only
  composition root. References the other three.
- `Bravo.Setup` (`net462`): the custom action library of the MSI packages. References no project, and none
  references it.

Dependency rules, each enforced by a test in `tests/Bravo.Architecture.Tests` or by the build:

- A project references only the projects listed for it above. `ProjectReferenceRule` fails on a reference that
  `ProductionProjects.AllowedReferences` does not list.
- `Bravo.Core` and `Bravo.Api` call no Windows-only API. The build reports such a call as CA1416, and the
  `build-and-test-linux` job builds and tests both projects on Linux. Windows-specific code gets an interface
  in `Bravo.Core` and an implementation in `Bravo.Platform.Windows`, or in `Bravo.Desktop` when it needs the
  main form or the UI thread.
- No static mutable state: state belongs to a service that the dependency injection container creates.
  `StaticMutableStateRule` fails on a static field whose value can change.
- Every project is in `Bravo.slnx`, and `Bravo.Portable.slnf` lists exactly the projects that do not target
  Windows. `SolutionMembershipRule` fails otherwise.

## Modules

In dependency order: a module uses only the modules above it.

| Module | What it does | Document |
| --- | --- | --- |
| Application host | Starts the process, builds the host, runs the main form and returns the exit code. Owns the build identity, the data directory and the `--dev-*` switches | `application-host.md` |
| HTTP API | Kestrel on the loopback address, the API token, CORS, problem details, JSON, and the events the host raises for the web UI. Each module below adds its own routes | `http-api.md` |
| Logging | A log file for each run, the buffer behind the diagnostics pane, and the Windows Event Log | `logging.md` |
| Settings and policies | The user settings file, and the administrator policies from the registry | `settings-and-policies.md` |
| Network and proxy | The configured proxy, the proxy credentials, the one HTTP handler, and the network error codes | `network-and-proxy.md` |
| Telemetry | Application Insights with the user's consent, and exception details with personal data redacted | `telemetry.md` |
| Main window and WebView2 | The main form, WebView2 and its failures, the file picker, and the system browser | `main-window.md` |
| Crash reporting | Unhandled exceptions, the crash report, and the reporter process | `crash-reporting.md` |
| Single instance and activation | One instance for each user and session; a second start redirects its activation to the first | `single-instance.md` |
| Updates | Reads the release feed and compares versions | `updates.md` |
| Power BI Desktop | The running instances, their reports, and opening a file | `power-bi-desktop.md` |
| Power BI service | Sign-in, cloud environments, the list of semantic models, and the account picture | `power-bi-service.md` |
| Model connections | Tabular Object Model connections to a model, local or through the XMLA endpoint | `model-connections.md` |
| Installer custom actions | The Power BI Desktop external tool registration and the installation telemetry | `installer-custom-actions.md` |
