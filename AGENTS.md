# AGENTS.md

## Build

| Task | Command | Run from |
| --- | --- | --- |
| Install the packages of the web UI | `npm ci` | `web/` |
| Build the web UI | `npm run build` | `web/` |
| Build the .NET code | `dotnet build Bravo.slnx` | the repository root |
| Test the .NET code | `dotnet test --solution Bravo.slnx` | the repository root |
| Test the window as CI does | `./scripts/test-window.ps1` | the repository root |
| Run Bravo in its window | `dotnet run --project src/Bravo` | the repository root |
| Run Bravo in a browser | `dotnet run --file scripts/bravo-web.cs` | the repository root |
| Build the installer | `dotnet build installer/Bravo.Installer.wixproj -c Release` | the repository root |
| Test the installer | `./scripts/test-installer.ps1` | the repository root |

Build the web UI before the .NET code: the .NET build copies `web/wwwroot` and `web/dist` into its output,
and the tests check that the host serves them.

`src/Bravo`, `src/Bravo.Platform.Windows` and their test projects target Windows. They build on Linux too,
but `dotnet test` only runs their tests on Windows. The tests in `tests/Bravo.Tests` use the real WebView2,
so the computer needs the WebView2 Runtime, which comes with Windows 11. They run one at a time and open
Bravo's window, which takes the focus. Some of them start `Bravo.exe` and fail while another Bravo is
running, the installed one included.

`scripts/test-window.ps1` runs the tests in `tests/Bravo.Tests` in Windows Sandbox, under the same conditions
as in CI: as administrator, and with file name extensions hidden, as Windows does by default. A test can pass
on your computer and fail there, so run the script before you push a change to the window, to a native dialog
or to their tests. It takes about six minutes and opens no window of Bravo on your computer. Only one
sandbox can run at a time, so don't run it together with `scripts/test-installer.ps1`.

Bravo's window shows the copy of the web UI in the build output, so build the web UI first and run
`dotnet run --project src/Bravo` again after every change to it. In a Debug build, the browser's developer
tools (F12), default context menu and keyboard shortcuts are on. A Release build (`-c Release`) turns them
off, as Bravo ships.

To open a report at startup, as Power BI Desktop does when the user clicks Bravo on the External Tools
ribbon, run `dotnet run --project src/Bravo -- --server=localhost:<port> --database=<name>`. The port is the
one that the report's `msmdsrv.exe` process listens on, and the name can be any text. To open the dataset of
a report with a live connection, use `--server=pbiazure://api.powerbi.com --database=<dataset ID>`, as Power BI
Desktop does for most reports, or
`--server=powerbi://api.powerbi.com/v1.0/myorg/<workspace> --database=<dataset name>`, as it does for most
projects (PBIP). To open a model on an Analysis Services server, use `--server=<server> --database=<database name>`.
If you don't have a server, use the engine of an open report as one: create another report with a live connection to
`localhost.:<port>`, and click Bravo there. Because of the dot after `localhost`, Bravo doesn't recognize the engine.

"Format Selected" on the Format DAX page and "Apply Changes" on the Manage Dates page change the open report,
and Power BI Desktop can't undo it. Try them only on a report made for that, never on another one that is
open: it may hold work that isn't saved. On a dataset of the Power BI service or a model on a server, "Format
Selected" changes it at once for everyone who uses it, without asking, so try it only on one made for that.

A Debug build keeps the user's settings and the browser's data in `%LOCALAPPDATA%\Bravo.Development`. A
Release build keeps them in `%LOCALAPPDATA%\Bravo`, the folder of the Bravo that may be installed on the
computer, so set the `BRAVO_DATA_FOLDER` environment variable to another folder before you run one.

Each user runs only one Bravo in a Windows session, whatever its build and data folder. Starting another one
passes its command-line arguments to the one that's running, so close that one first to try a new build.

`scripts/bravo-web.cs` starts Bravo without its window, on Windows or Linux, and prints the address to
open in a browser. Claude's browser pane starts it from `.claude/launch.json`. Use it to work on the web
UI and to test it by hand:

- It serves the web UI from `web/wwwroot` and `web/dist`, so after you rebuild the web UI you only need
  to reload the page. After a change to the .NET code, restart the script and reload the page.
- While you work on the web UI, build it with `npm run build:UI`, or keep `npm run watch:UI` running. A
  development build writes to the browser console, and a production build silences it.
- It has no window, so it can't show native dialogs: "Browse..." in the page's "Open" dialog, in the options
  and on the Manage Dates page, "New Template" in the options, and "Export Selected" on the Export Data page do
  nothing.
- Format DAX sends the measures to the real DAX Formatter service, so open only models that you can send. To
  try the page without sending anything, set the `HTTPS_PROXY` environment variable to `http://127.0.0.1:9`.
- It writes the host's warnings and errors to its console, so a call that fails with 500 shows its
  exception there. `Bravo.exe` doesn't log anything yet.
- While it runs, `dotnet build scripts/bravo-web.cs` fails because its files are locked (MSB3027). Stop
  the script first, or build with `--artifacts-path` and a folder outside the repository.
- To call the API yourself, read the key, which changes every time the host starts, from the `Location`
  header of `curl -si -H "Sec-Fetch-Site: none" http://127.0.0.1:<port>/` and send it as
  `Authorization: Bearer <key>`.
- At startup the page still calls a route of the 1.x API that doesn't exist yet, `GET api/GetCurrentVersion`,
  and changing the theme calls another, `GET api/ChangeTheme`. With diagnostics turned on in Options, the
  page calls `GET api/GetDiagnostics` every 5 seconds. Until those routes come back, the browser logs a 404
  for each call, and a development build also logs the page's own error for `GetCurrentVersion` and
  `ChangeTheme`. A file that isn't a valid VPAX file adds a 400, and a development build also logs the page's
  error for it. Treat any other error in the console as a bug, including a violation of the page's content
  security policy.

Never install, upgrade or uninstall Bravo on the computer you work on: uninstalling Bravo 1.x deletes the
user's settings and sign-in. `scripts/test-installer.ps1` tests the installer in Windows Sandbox instead, and
takes about eight minutes. CI builds the installer but doesn't test it, so run the script after every change
to `installer/`. The installer's custom action, `installer/Bravo.Installer.Actions`, isn't part of the
solution. It's built together with the installer.

## Architecture

Bravo runs only on Windows, but the code is organized so that WinForms can be swapped for another UI
toolkit and Bravo can be ported to other operating systems.

| Project | Contents | Put a file here if |
| --- | --- | --- |
| `src/Bravo` | The executable: the window, WebView2, native dialogs, and the composition and lifetime of the application | it would change if another UI toolkit replaced WinForms |
| `src/Bravo.Platform.Windows` | What only Windows can do: the registry, the processes and engines of Power BI Desktop, Credential Manager | it can't run on another operating system |
| `src/Bravo.Host` | The API that the web UI calls and the server that runs it: the routes, their security and errors, and the web UI's files | it deals with HTTP |
| `src/Bravo.Core` | What Bravo does: the features, access to Power BI Desktop and the Power BI service, the settings | none of the rows above applies |

Use the first row that applies. Project references point toward `Bravo.Core`, which doesn't reference any
other Bravo project, ASP.NET Core or WinForms. Don't create a project until there's code to put in it.

`src/Bravo.Core/Features/ManageDates/Assets/` holds the 1.x templates of Manage Dates, which the build copies
next to the program. No code uses their schemas, which are in `src/Assets/ManageDates/Schemas/`, outside the
projects: the templates that users write link to that address on the `main` branch, so never move or rename
them. Until its redesign, Manage Dates does what Bravo 1.x does, known defects included: don't correct them.

## Principles

Follow these principles. If you think one of them doesn't fit a change, explain why to the
maintainer and propose an alternative instead of quietly doing something else. The same goes for
design choices already in the code: stay consistent with them unless the maintainer agrees to a
change.

1. Make the logic easy to read. Each type represents one concept, and each method reads like the
   list of steps it performs, all at the same level of detail. Keep logic with the data it uses: a
   private method that only works on another type's data belongs in that type, unless that would
   cross a project boundary.
2. Draw boundaries where things change independently: the UI toolkit, the operating system, the
   API that the web UI calls, and the features. Code that changes together stays together.
3. Let project references enforce the direction of dependencies. Feature code knows nothing about
   the window, HTTP or Windows.
4. Treat each feature (Analyze Model, Format DAX, Export Data, Manage Dates) as a vertical slice.
   It has a folder named after it, `Features/<Feature>/`, in every project that contains code for it
   and in their test projects, and it owns its endpoints, logic, types and tests. A feature never uses
   another feature, and code moves out of a feature only when a second feature needs it.
5. Keep components general and let the application make Bravo's decisions. Components such as the
   web view, the API host and access to Power BI Desktop expose options and events, and the code
   that composes them sets those options and handles those events.
6. Use the framework the way it was designed to be used: the generic host, dependency injection,
   options, logging, problem details, Minimal APIs, `TimeProvider` and `IHttpClientFactory`. Don't
   build abstractions on top of them.
7. Add an interface only at a real boundary: the operating system, the UI toolkit, an external
   service, or a native dialog, which waits for a person to answer it. Don't add one just so that a
   class can be mocked; test with the real implementations. Don't design for future needs other than
   the two named under Architecture.
8. Encapsulate by default. Make types `internal`, and `sealed` unless a derived class needs more. Keep
   data immutable and don't use mutable static state. When another assembly, a test project included,
   needs a type, grant it `InternalsVisibleTo` in the project file instead of making the type `public`.
9. Other programs, installed versions of Bravo and the users' own files depend on some of its
   behavior: the command-line options, the name of the pipe by which Bravo finds the one that is
   already running and the messages that it sends through it, the 1.x settings file, the policy keys
   in the registry, the registration as a Power BI Desktop external tool, the options and the
   annotations that Manage Dates stores in a model, the date templates that users write and the
   address of their schemas, the routes and files used by the published VS Code extension, the MSI
   upgrade code and the registry values that the installer reads back, the names of stored
   credentials, the update feed that installed versions read, and the names of telemetry events.
   Preserve all of these and cover each one with a test. Everything else can change.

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
- Copy the parameters of a primary constructor into `private readonly` fields and use the fields, in
  test classes too. In `src/`, write event handlers as named private methods, or as lambdas if they need
  a local variable, and keep events, and the code that subscribes to them, in alphabetical order.
- Put API routes under `/api` and name them after resources: nouns in kebab-case, plural for
  collections. An operation that doesn't create, read, update or delete a resource is
  `POST /api/<resource>/<action>`, such as `POST /api/vpax/analyze`. An endpoint answers with records of
  its own, built from the objects of `Bravo.Core`: never serialize a type of `Bravo.Core`.
- The routes under `/TemplateDevelopment` are the only API routes outside `/api`. The published VS Code extension,
  which can't be changed, calls them with a key of its own. They go away when a new version of the extension uses
  `/api`, so don't add any.
- Never enable CORS, and never let the API key travel in a cookie, in a query string or in a response
  of the host. A key in the `Authorization` header, which a page of another site can't send, is what
  keeps other sites out of the API.
- The API reports every error as problem details (RFC 9457):
  - The host's own errors, such as 401, 404 or 413, carry only the framework's default members, and
    the page tells them apart by their status.
  - A problem caused by an exception, either an unhandled one behind a 500 or a feature's expected
    error, carries the exception and its stack trace in an `exception` member, but only to a caller
    with the API key. The page shows it in the diagnostics pane and in the text that "Copy Error"
    copies, never in its HTML.
  - `Bravo.Core` returns an expected failure as an `Error` in a `Result`, instead of throwing an
    exception. Each feature or component lists its errors in a class of its own, such as
    `DesktopReportErrors`, and an error keeps the exception that caused it. The endpoint answers with
    `result.ToHttpResult(...)` or `error.ToBadRequest()`, which turn the error's code into the
    problem's `type`.
  - Give every new error code a localized message in `web/model/exceptions.ts`, unless the error appears
    only in a native dialog.
- The host sends a content security policy with every file of the web UI. The page runs script only
  from its own files and never through `eval`, so don't add inline script, event handler attributes
  or an `eval` source map. The 1.x page still puts data into its markup in many places, which the
  policy doesn't stop: don't copy that in new code.
- Tests:
  - A test project mirrors the folders of its project. Tests that drive a feature through Bravo's
    window go in `tests/Bravo.Tests/Features/<Feature>/`.
  - Name a test `<Member>_<Behavior>`, such as `Close_EndsBrowserProcesses`.
  - Build test inputs, such as VPAX files, in code. Don't add binary files to the repository.
  - Put code that several test projects need in `tests/Shared/`, and link it from their project files.
- Write comments, XML documentation and Markdown in plain, natural English, the way a native
  English-speaking developer would. Add a comment only for what the code can't show, such as the
  reason for a choice or a constraint imposed from outside, and put it where it applies. Add a line to
  this file only for what an agent can't learn from the code it's changing: how to build, run and
  test, a prohibition, a rule that spans many files, or a choice that isn't obvious.
