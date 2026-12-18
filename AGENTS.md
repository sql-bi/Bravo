# AGENTS.md

## Build

| Task | Command | Run from |
| --- | --- | --- |
| Install the packages of the web UI | `npm ci` | `web/` |
| Build the web UI | `npm run build` | `web/` |
| Build the .NET code | `dotnet build Bravo.slnx` | the repository root |
| Test the .NET code | `dotnet test --solution Bravo.slnx` | the repository root |
| Run Bravo in its window | `dotnet run --project src/Bravo` | the repository root |
| Run Bravo in a browser | `dotnet run --file scripts/bravo-web.cs` | the repository root |

Build the web UI before the .NET code: the .NET build copies `web/wwwroot` and `web/dist` into its output,
and the tests check that the host serves them.

`src/Bravo` and `tests/Bravo.Tests` target Windows. They build on Linux too, but `dotnet test` only runs
their tests on Windows. Those tests use the real WebView2, so the computer needs the WebView2 Runtime,
which comes with Windows 11. They run one at a time and open Bravo's window, which takes the focus, and
one test starts `Bravo.exe` and closes it.

`dotnet run --project src/Bravo` builds Bravo and opens its window. The window shows the copy of the web
UI in the build output, so build the web UI first and run the command again after every change to it. In
a Debug build, the browser's developer tools (F12), default context menu and keyboard shortcuts are on. A
Release build (`-c Release`) turns them off, as Bravo ships. The browser keeps its data in
`%LOCALAPPDATA%\Bravo\WebView2`.

`scripts/bravo-web.cs` starts Bravo without its window, on Windows or Linux, and prints the address to
open in a browser. Claude's browser pane starts it from `.claude/launch.json`. Use it to work on the web
UI and to test it by hand:

- It serves the web UI from `web/wwwroot` and `web/dist`, so after you rebuild the web UI you only need
  to reload the page. After a change to the .NET code, restart the script and reload the page.
- While you work on the web UI, build it with `npm run build:UI`, or keep `npm run watch:UI` running. A
  development build writes to the browser console, and a production build silences it.
- It listens on the port in the `PORT` environment variable, or on a free port if `PORT` isn't set.
- It writes the host's warnings and errors to its console, so a call that fails with 500 shows its
  exception there. `Bravo.exe` doesn't log anything yet.
- The API refuses any call that doesn't carry the API key, which the host creates each time it starts.
  The script gives the key to a browser that opens its address, so the page works without any extra step,
  and a reload gets the key again. To call the API yourself, read the key from the `Location` header of
  `curl -si -H "Sec-Fetch-Site: none" http://127.0.0.1:<port>/` and send it as
  `Authorization: Bearer <key>`.
- At startup the page still calls three routes of the 1.x API that don't exist yet: `GET api/GetOptions`,
  `POST api/UpdateOptions` and `GET api/GetCurrentVersion`. The connect dialog also calls
  `GET api/ListReports` when it opens and every 10 seconds while it stays open, whichever tab it shows.
  Until those routes come back, the browser logs a 404 for each call, and a development build also logs
  the page's own error for `GetOptions` and `GetCurrentVersion`. A file that isn't a valid VPAX file adds
  a 400, and a development build also logs the page's error for it. Treat any other error in the console
  as a bug, including a violation of the page's content security policy.

## Architecture

Bravo runs as a single process. A WinForms window hosts WebView2, which shows the web UI in `web/`,
and the web UI calls an API that Bravo hosts in the same process. Bravo runs only on Windows, but
the code is organized so that WinForms can be swapped for another UI toolkit and Bravo can be
ported to other operating systems.

| Project | Contents | Put a file here if |
| --- | --- | --- |
| `src/Bravo` | The executable: the window, WebView2, native dialogs and the composition of the application | it would change if another UI toolkit replaced WinForms |
| `src/Bravo.Platform.Windows` | What only Windows can do: the registry, Power BI Desktop processes, Credential Manager | it can't run on another operating system |
| `src/Bravo.Host` | How Bravo runs and serves the web UI: the application lifetime, the API, its security and its errors | it deals with HTTP or with the application lifetime |
| `src/Bravo.Core` | What Bravo does: the features, access to Power BI Desktop and the Power BI service, the settings | none of the rows above applies |

Use the first row that applies. Project references point toward `Bravo.Core`: `Bravo` references
`Bravo.Host` and `Bravo.Platform.Windows`, and both of them reference `Bravo.Core`, which doesn't
reference any other Bravo project, ASP.NET Core or WinForms. Don't create a project until there's
code to put in it. Tests for a project go in `tests/<Project>.Tests`.

Each project keeps a feature's code in `Features/<Feature>/`, such as
`src/Bravo.Core/Features/AnalyzeModel/`, and its test project mirrors it. In `Bravo.Core` the folder
holds what the feature does: its object model, its logic and its `<Feature>Exception`. In
`Bravo.Host` it holds the feature's API: a `Map<Feature>Api` extension with the endpoints and their
response types, an `Add<Feature>` extension with the feature's services, and its exception handler.
`BravoHostBuilder` calls both, so `Bravo.exe`, `scripts/bravo-web.cs` and the host's tests all get
every feature. Code that doesn't belong to a feature is organized by component, such as
`src/Bravo.Host/Authentication/`.

## Principles

Follow these principles. If you think one of them doesn't fit a change, explain why to the
maintainer and propose an alternative instead of quietly doing something else. The same goes for
design choices already in the code: stay consistent with them unless the maintainer agrees to a
change.

1. Make the logic easy to read. Each type represents one concept, and each method reads like the
   list of steps it performs, all at the same level of detail.
2. Draw boundaries where things change independently: the UI toolkit, the operating system, the
   API that the web UI calls, and the features. Code that changes together stays together.
3. Let project references enforce the direction of dependencies. Feature code knows nothing about
   the window, HTTP or Windows.
4. Treat each feature (Analyze Model, Format DAX, Export Data, Manage Dates) as a vertical slice.
   It has a folder named after it under `Features/` in every project that contains code for it, and
   it owns its endpoints, logic, types and tests. A feature never uses another feature, and code
   moves out of a feature only when a second feature needs it.
5. Keep components general and let the application make Bravo's decisions. Components such as the
   web view, the API host and access to Power BI Desktop expose options and events, and the code
   that composes them sets those options and handles those events.
6. Use the framework the way it was designed to be used: the generic host, dependency injection,
   options, logging, problem details, Minimal APIs, `TimeProvider` and `IHttpClientFactory`. Don't
   build abstractions on top of them.
7. Add an interface only at a real boundary: the operating system, the UI toolkit or an external
   service. Don't add one just so that a class can be mocked; test with the real implementations.
   Don't design for future needs other than the two named under Architecture.
8. Encapsulate by default: make types `internal` and `sealed` unless another assembly or a derived
   class needs more, keep data immutable, and don't use mutable static state.
9. Other programs and installed versions of Bravo depend on some of its behavior: the 1.x settings
   file, the policy keys in the registry, the registration as a Power BI Desktop external tool, the
   routes and files used by the published VS Code extension, the MSI upgrade code, the names of
   stored credentials, the update feed that installed versions read, and the names of telemetry
   events. Preserve all of these and cover each one with a test. Everything else can change.

## Code

- `.editorconfig` is based on the one in dotnet/runtime. Follow the runtime's
  [coding style](https://github.com/dotnet/runtime/blob/main/docs/coding-guidelines/coding-style.md)
  and, for names and API design, the
  [.NET Framework Design Guidelines](https://learn.microsoft.com/dotnet/standard/design-guidelines/).
- Before you design a component, find the closest equivalent in Microsoft's code (dotnet/aspnetcore,
  dotnet/runtime, dotnet/maui) or in AvaloniaUI, and follow how it divides types and
  responsibilities. Keep in mind that these are libraries: copy how they structure components, but
  don't give application code a public API like theirs.
- Name folders and namespaces after components or features, never after kinds of types
  (`Controls`, `Extensions`) or layers (`Http`). The one exception is the `Fakes` folder of a test
  project: it holds the test doubles, each named after what it replaces with a `Fake` prefix, such
  as `FakeDialogService`.
- Name an extension that sets up a framework feature with Bravo's settings after the framework's
  own method, with Bravo in it: `AddBravoProblemDetails` for `AddProblemDetails`,
  `ConfigureBravoHttpJsonOptions` for `ConfigureHttpJsonOptions`. An extension for one of Bravo's
  own components keeps the component's name, such as `UseWebUI`.
- The API reports every error as problem details (RFC 9457). The host's own errors (401, 404, 405,
  413, 500) carry only their status, and the page tells them apart by it. A problem caused by an
  exception, either an unhandled one behind a 500 or a feature's expected error, also carries the
  exception and its stack trace in an `exception` member, but only to a caller with the API key. The
  page shows it in the diagnostics pane and in the text that "Copy Error" copies, never in its HTML.
- A feature reports an expected error, such as a file that isn't a valid VPAX, by throwing its own
  exception from `Bravo.Core`, named `<Feature>Exception`. The exception carries a `<Feature>Error`
  value that says which error it is, and the exception that caused it, if any, as its inner
  exception. The feature's `<Feature>ExceptionHandler` in `Bravo.Host`, an `IExceptionHandler`,
  handles only that exception. It answers with a problem that has the `type` and the fixed English
  title of that `<Feature>Error` value, such as
  `https://docs.sqlbi.com/bravo/problems/analyze-model/invalid-vpax-file`, and in `detail` the
  message of the inner exception, or of the feature's exception when there's none. The page maps
  each `type` to a localized message in `web/model/exceptions.ts` and shows the `detail` under it, as
  text. Any other exception becomes a 500.
- The host sends a content security policy with every file of the web UI (`src/Bravo.Host/WebUI/`).
  The page runs script only from its own files and never through `eval`, so don't add inline script,
  event handler attributes or an `eval` source map. When the page needs something from another
  origin, such as a frame, add the origin to the policy's directive for it and to the host's test.
- Write comments, XML documentation and Markdown in plain, natural English, the way a native
  English-speaking developer would. Add a comment only for what the code can't show, such as the
  reason for a choice or a constraint imposed from outside.
