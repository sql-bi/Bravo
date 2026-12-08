# Web UI

The web UI is the page that the main window displays. It's TypeScript and LESS code in `web/`, bundled by
webpack, and it communicates with the host only through the [HTTP API](http-api.md). It runs the same way in the
main window and in a browser. The features that don't have a route in the API yet, such as Analyze Model, Format
DAX, Manage Dates, and Export Data, show the message "This feature is not available yet."

## How it works

### Build

The commands run in `web/` with Node.js 26 and npm. `devEngines` in `web/package.json` pins that version line,
and npm fails on any other.

- A bundle is `js/main.js` and `css/main.css`, plus `js/main.js.LICENSE.txt` in the release bundle and
  `css/main.css.map` in the development bundle. `npm run build:Release` writes the release bundle to
  `artifacts/web`. `npm run build:UI` writes the development bundle to `web/wwwroot`, which a build of
  `Bravo.Desktop` that isn't a release build copies next to `Bravo.exe`.
- `web/wwwroot` holds the static files that ship with the bundle: `index.html`, the icons, the fonts, and the
  images. Git ignores the `js` and `css` folders that the development build adds there.
- Every build script first runs `npm run check`, which generates the API client and then type-checks the
  sources and the unit tests with `tsc`, and then the window tests (`tsc -p window-tests`). webpack only
  transpiles (`ts-loader` with `transpileOnly`).
- The stylesheet goes through `less-loader` and webpack's built-in CSS support, with `url()` left as written.
  Only the JavaScript is minified. `webpack.config.js` explains why the CSS isn't.

### Start

The page starts in `web/main.ts`:

1. If `prefers-color-scheme` is dark, the page adds the `dark` class before any request. In the main window,
   the host has already set the preferred color scheme from the user's theme, so the page doesn't flash in the
   other theme while it waits for the options.
2. It reads the API base URL and token from `window.bravoHost`, which whoever serves the page defines before any
   script runs: WebView2 in the main window ([main window](main-window.md#webview2)) or the development server.
   There's no other configuration object and no code path that depends on where the page runs.
3. It sends `GET /application`, `GET /options`, `GET /policies`, and `GET /telemetry` together, and then creates
   the controllers in order. The other modules import the controllers from `main.ts`, so a module reads them
   when a function runs, never when the module loads.
4. If any step fails, `showStartFailure` (`web/view/start-failure.ts`) replaces the page with the error and a
   Retry button. Without options it can't read the user's language, so it uses the browser language and takes
   its two strings from the locale that `findLocale` returns.

### API client

- The client is generated, not written by hand. `npm run check` runs [Orval](https://orval.dev)
  (`web/orval.config.mjs`), which reads `src/Bravo.Api/openapi.json` and writes `web/generated/bravo.ts`: one
  function for each route, named after its operation ID, and the request and response types. Because every
  build script generates the client, Git ignores the folder, and a clean clone needs no other step.
- Every generated function calls the host through `hostFetch` (`web/controllers/host-fetch.ts`), which adds the
  base URL and the token, passes on the caller's `AbortSignal`, and throws a `HostProblem` for an error response.
- Apart from the startup requests in `main.ts` and `GET /events` in `HostEvents`, the page calls the host through
  `Host` (`web/controllers/host.ts`). A method with a route calls the client through `apiClientCall` and
  returns what the client returns, with its generated types and the host's names. `Host.apiCall` stands in for
  the routes that don't exist yet. It sends nothing and fails with the "not available" error.
- A failed call is an `AppError` (`web/model/exceptions.ts`). A 409 response is an error that a use case
  anticipated, and the page shows it by its problem code, through the table in `web/model/problem-texts.ts`.
  The table is typed by the generated `ProblemCode`, so the type check fails until a new code has a text. The
  page shows any other error by its status.
- After a contract change ([HTTP API](http-api.md#rules)), build the web UI. Its type check reports every call
  that no longer fits.

### Host events

`HostEvents` (`web/controllers/host-events.ts`) reads the host events by long polling `GET /events`, one request
at a time, and waits from 1 to 30 seconds before it tries again after a failure. The page has no message
channel with the window, so everything that the host tells it arrives as an event.

- `Activation` opens the report of a running Power BI Desktop instance. When the server is in the cloud (the
  prefixes in `HostEvents.CloudServerSchemes`), it opens the semantic model whose ID is the database name
  instead.
- `SettingsReadFailed` shows a notification that the default settings are in use.

The page stores the number of the next event with the API base URL in `sessionStorage`. The main window
reloads the page after a render process failure, and `GET /events` without a number returns every event that
the host still holds, so without it a reloaded page would open the activations again.

### Sign-in

`Auth` (`web/controllers/auth.ts`) remembers the last account in `localStorage` and signs it in silently when
the page starts (`Auth.startupSignIn`). A `Host` method that needs the Power BI service goes through
`callWithSignIn`: it waits for that sign-in and, on `SignInRequired`, has the user sign in and tries once more.
No other code opens the sign-in dialog for a failed call. The host owns the sign-in
([Power BI service](power-bi-service.md)).

### Options

`OptionsController` (`web/controllers/options.ts`) holds the options from `GET /options` and saves them, whole,
with `PUT /options`. An option that has a policy is locked ([settings and policies](settings-and-policies.md)).
`customOptions` is the page's own object, such as the sidebar state, the language, and the date templates, and
the host stores it as it is. The options dialog renders each option with `Renderer.Options.render`
(`web/helpers/renderer.ts`). An option that asks for confirmation before it changes, through `onBeforeChange`,
goes back to its previous value when the answer is no or the question fails.

### Diagnostics and telemetry

- `Logger` (`web/controllers/logger.ts`) reads `GET /log` every 5 seconds while the diagnostic level isn't None,
  and the diagnostics pane shows the host's records with the page's own errors.
- `Telemetry` (`web/controllers/telemetry.ts`) sends the page's telemetry with the Application Insights
  JavaScript SDK ([telemetry](telemetry.md#web-ui)), only when `GET /telemetry` returns a connection string and
  the user consents.
- `Logger.GithubIssueUrl` opens the bug report form and fills in the version and the logs, as the Report on
  GitHub button of the unhandled exception dialog does ([crash reporting](crash-reporting.md)). It also fills in
  the problem description with the error message.

### Texts

The texts are in `web/model/i18n`, one file for each language. A text that a language doesn't have is shown in
English. The texts, their string keys, and the CSS classes say "dataset" where the code says "semantic
model".

### Development server

`npm run serve:host` builds and starts a development build of the host with `--dev-origin` and
`--dev-connection-file`, in the default development data directory. `npm run serve:UI` serves the page at
`http://127.0.0.1:8098`, rebuilds it on every change, and defines `window.bravoHost` from the connection file.

## Rules

- Call the host only through `Host` and the generated client. Don't write a type or an enum that the client
  already has.
- When a feature gets its route, replace `apiCall` in its `Host` methods with `apiClientCall`, use the generated
  types, and change the window tests that expect "This feature is not available yet."
- Handle a new kind of host event in `HostEvents`.
- Save the options only for a change that the user makes. Loading or showing them never saves, and a stored
  value that the page can't verify stays as it was.
- Keep these values equal to the host's:
  - `HostEvents.CloudServerSchemes` and the list in `TabularConnectionFactory`.
  - The tags that `web/helpers/utils.ts` removes and `PersonalDataRedactor.SensitiveTagNames`
    (`PersonalDataRedactorTests` checks them).
  - `@window-back-color` and `@window-back-color-dark` in `web/css/colors.less` and the `MainForm` background
    colors (`MainFormTests` checks them).
  - The fields of `Logger.GithubIssueUrl`, the unhandled exception dialog, and
    `.github/ISSUE_TEMPLATE/bug_report.yml`.
- Encode every value in a URL query string.
- Keep Orval pinned to an exact version in `package.json`, because another version can generate a different
  client.

## Tests

### Unit tests

The unit tests in `web/tests` run on [Vitest](https://vitest.dev) in jsdom (`npm test`). Each file is at the path
of the module it tests. They cover the modules that read the API contract (`host-fetch`, `host-events`, `host`,
`auth`, the host records in `logger`, the errors and their texts), the start of the page (telemetry, the
sidebar, the theme, and the start failure page), and a few values that other code depends on, such as the
feature flags in `web/model/tabular.ts`. The window tests cover the other views in a real browser engine.

- `main.ts` starts the whole page when it loads, so a test replaces it with the stubs in `tests/main-mock.ts`
  (`vi.mock`), and mocks the generated client where the test answers in place of the host.
- A test of timed behavior advances the clock itself (`vi.useFakeTimers`).
- Vite transforms TypeScript namespaces only in part: a variable that a namespace exports (`export var`,
  `export let`) isn't exported, and every run shows a warning.

### Window tests

The window tests in `web/window-tests` run on [Playwright Test](https://playwright.dev) against the real
application window (`npm run test:window`), one `*.spec.ts` file for each part of the page. They start
`artifacts/bin/Bravo.Desktop/release/Bravo.exe`, which shows the development bundle that its build copied, so run
`npm run build:UI` and then `dotnet build src/Bravo.Desktop -c Release` first. They need Windows and the
WebView2 Runtime, but no Playwright browser.

- **Fixture.** `window-tests/bravo.ts` starts the application for each test with a new temporary data directory
  (`--dev-data-folder`), so no test reads or writes the developer's data. It waits until WebView2 lists the
  page, attaches with `connectOverCDP`, and sets the page size to 1280×800. At the end it closes the window as
  a user does, expects exit code 0, waits for the WebView2 processes of that directory to exit, and deletes the
  directory. A second start of the application in a test gets the same directory, because the single instance
  key includes it ([single instance](single-instance.md)).
- **Fixture options.** A test can start the application with a settings file, with policy values in a key of
  its own under `HKEY_CURRENT_USER\Software\Bravo.Tests` (`--dev-policy-key`), with a test update feed
  (`--dev-update-feed`), with a loopback test proxy, or with a loopback telemetry endpoint that keeps every item
  (`--dev-telemetry-endpoint`).
- **DevTools port.** WebView2 opens the Chrome DevTools Protocol port from a browser argument
  (`window-tests/webview-settings.ts`). A process that isn't elevated passes it in the
  `WEBVIEW2_ADDITIONAL_BROWSER_ARGUMENTS` environment variable, which WebView2 ignores in an elevated process.
  The GitHub Actions runner is elevated, so there, and only when `GITHUB_ACTIONS` is `true`, the fixture writes
  the argument as the machine policy `AdditionalBrowserArguments` for `Bravo.exe` under
  `HKLM\SOFTWARE\Policies\Microsoft\Edge\WebView2`. It refuses to replace a value that is already there, and it
  deletes its own after each test and in `window-tests/global-teardown.ts`. In any other elevated terminal it
  writes nothing and fails. Run the tests from a terminal that isn't elevated.
- **One test at a time.** Every test on the runner writes the same policy value, so the tests don't run in
  parallel. Don't build `Bravo.Desktop` while they run, because the build replaces the executable.
- **Requests that the host must not handle.** Before the action that sends such a request, the test calls a
  fixture method that answers it in place of the host with `page.route`: opening a link, asking for proxy
  credentials or deleting them, listing the Power BI Desktop reports, choosing and opening a file, signing in,
  and listing the semantic models. So no test opens the default browser, shows a Windows dialog, changes
  Windows Credential Manager, starts Power BI Desktop, or signs in. Two tests let the host list the reports that
  are open in Power BI Desktop on the computer, which changes nothing.
- **Secrets.** A test never reads the headers of a request or the API token.
- **Waiting.** A test waits for an event or a page state, never for a fixed time, except two tests that show
  that nothing else happens: the start test waits 12 seconds, longer than the 10-second timer of the Power BI
  Desktop reports, and the telemetry policy test waits 20 seconds, longer than the 15 seconds after which the
  page sends what it tracked.
- **Language.** A test that reads text expects the English text, which the page shows on an English Windows.
- **Failures.** No test is retried. A failed test keeps its trace and a screenshot in
  `artifacts/window-tests/results`, and a failed start also keeps the page's console messages and requests and
  the host log files. A trace contains the request headers, and so the API token of a process that has exited.

`npm run screens -- take <name>` takes screenshots of the welcome page, each options section, and an error page
in both themes, and `npm run screens -- compare <name> <name>` compares two sets byte for byte. Use it to check
that a build change leaves the page as it was, on the same computer. It isn't a window test, and CI doesn't run
it.
