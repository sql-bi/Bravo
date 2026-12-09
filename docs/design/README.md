# Design

This is the index of the design documents. Each module of the host has one document in this folder that
explains what the module is for, the rules it follows, and how it works at a high level. This index covers what
applies to every module: the projects and their dependency rules.

The document for a module is written together with the module. If a document isn't here yet, the module isn't
in the tree yet.

## Projects

There are five projects under `src/`, each tested by `tests/<project>.Tests`:

- `Bravo.Core` (`net10.0`) contains the use cases, the model, and an interface for everything a use case needs
  from outside the process. It references no other project.
- `Bravo.Api` (`net10.0`) contains the HTTP API that the web UI calls. It references `Bravo.Core`.
- `Bravo.Platform.Windows` (`net10.0-windows`) contains the implementations that call Windows and don't need a
  window. It references `Bravo.Core`.
- `Bravo.Desktop` (`net10.0-windows`) is `Bravo.exe`. It contains the main form, WebView2, the dialogs, and the
  only composition root. It references the other three projects.
- `Bravo.Setup` (`net462`) contains the custom actions of the MSI packages. It references no project, and it
  compiles `TelemetryIdentity.cs` from `Bravo.Core`.

Each of the following dependency rules is enforced by a test in `tests/Bravo.Architecture.Tests` or by the
build:

- A project references only the projects listed for it above. `ProjectReferenceRule` fails if a project has a
  reference that `ProductionProjects.AllowedReferences` doesn't list.
- `Bravo.Core` and `Bravo.Api` don't call Windows-only APIs. The build reports such a call as CA1416, and the
  `build-and-test-linux` job builds and tests both projects on Linux. Put Windows-specific code behind an
  interface in `Bravo.Core`, and implement it in `Bravo.Platform.Windows`, or in `Bravo.Desktop` if it needs the
  main form or the UI thread.
- There is no static mutable state. State belongs to a service that the dependency injection container creates.
  `StaticMutableStateRule` fails if the value of a static field can change.
- Every project under `src/` and `tests/` is in `Bravo.slnx`, and `Bravo.Portable.slnf` lists exactly the
  projects that don't target Windows. `SolutionMembershipRule` fails otherwise.

## Modules

The modules are listed in dependency order. A module uses only the modules above it.

| Module | What it does | Document |
| --- | --- | --- |
| Application host | Starts the application, builds the host, runs the main form, and returns the exit code. Provides the build type, the data directory, and the `--dev-*` options | [application-host.md](application-host.md) |
| HTTP API | Kestrel on the loopback address, the API token, CORS, problem details, JSON, and the events that the host raises for the web UI. Each module below adds its own routes | [http-api.md](http-api.md) |
| Logging | A log file for each run, the buffer behind the diagnostics pane, and the Windows Event Log | [logging.md](logging.md) |
| Settings and policies | The user settings file and the administrator policies in the registry | [settings-and-policies.md](settings-and-policies.md) |
| Network and proxy | The configured proxy, the proxy credentials, the shared HTTP handler, and the network error codes | [network-and-proxy.md](network-and-proxy.md) |
| Telemetry | Application Insights with the user's consent, and exception details with personal data redacted | [telemetry.md](telemetry.md) |
| Main window and WebView2 | The main form, WebView2 and its failure handling, the file picker, and the default browser | [main-window.md](main-window.md) |
| Crash reporting | Unhandled exceptions: the log record, the telemetry, and the dialog | [crash-reporting.md](crash-reporting.md) |
| Single instance and activation | One instance per user, session, data directory, and elevation level. A second launch redirects its activation to the running instance | [single-instance.md](single-instance.md) |
| Updates | Reads the update feed, compares the release with the running application, and returns the release file for this copy | [updates.md](updates.md) |
| Power BI Desktop | Lists the reports that are open in Power BI Desktop and whether the application can connect to their models, and opens Power BI Desktop files | [power-bi-desktop.md](power-bi-desktop.md) |
| Power BI service | Sign-in, cloud environments, the list of semantic models, and the account picture | [power-bi-service.md](power-bi-service.md) |
| Model connections | Tabular Object Model connections to a model, local or through the XMLA endpoint | [model-connections.md](model-connections.md) |
| Installer custom actions | The Power BI Desktop external tool registration, the installation telemetry, and the removal of the data directory | [installer-custom-actions.md](installer-custom-actions.md) |

## Web UI

The web UI in `web/` is TypeScript code that communicates with the host only through the HTTP API.
[web-ui.md](web-ui.md) explains how it starts, how it calls the API, and how it is tested.

## Installer

The MSI packages in `installer/` install the application per machine or per user. [installer.md](installer.md)
explains what they install, the values that installed versions and deployments depend on, how they're built, and
how they're tested.

## Release

The release workflow, `.github/workflows/release.yml`, builds the six release files
([updates](updates.md#release-files)), signs the packages and the host files in them, runs the package tests on the
signed packages, and creates a draft GitHub release. `release/Release.psm1` writes the download list and the update
feed ([updates](updates.md#update-feed)). The comments in the workflow explain how it works and what a dry run tests.
