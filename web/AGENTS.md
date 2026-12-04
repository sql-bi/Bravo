# AGENTS.md

Instructions for agents working on the web UI in `web/`. They add to the [repository instructions](../AGENTS.md).

`web/` holds the web UI of the previous implementation: TypeScript and LESS, bundled by webpack. Through the client
generated from the OpenAPI document it reads the application data, options, events, latest release, telemetry
settings, host log and Power BI Desktop reports, opens links in the browser, asks for proxy credentials, signs in to
the Power BI service and lists its semantic models. Calls from features that have not moved yet go through
`Host.apiCall`, which sends nothing and fails at once with the error "This feature is not available yet." Run the
commands in `web/` with Node.js 26 and npm: `package.json` pins that line in `devEngines`, and npm fails on any other.

| Task | Command |
| --- | --- |
| Install the dependencies from the lockfile | `npm ci` |
| Build the release bundle into `artifacts/web` | `npm run build:Release` |
| Build the release bundle into another folder | `npm run build:Release -- --output-path <folder>` |
| Build the development bundle into `web/wwwroot` | `npm run build:UI` |
| Rebuild the development bundle on every change | `npm run watch:UI` |
| Start a development host for a page in a browser | `npm run serve:host` |
| Serve the page to a browser and rebuild on every change | `npm run serve:UI` |
| Generate only the host API client | `npm run generate:api` |
| Type-check the sources and the tests | `npm run check` |
| Run the unit tests | `npm test` |
| Run the unit tests in one file | `npx vitest run tests/controllers/host-fetch.test.ts`, after `npm run generate:api` |
| Run the window tests, after the two builds they need | `npm run test:window` |
| Run the window tests in one file | `npx playwright test window-tests/start.spec.ts` |
| Take the window screenshots into `artifacts/screens/<name>`, after the same two builds | `npm run screens -- take <name>` |
| Compare two sets of screenshots byte for byte | `npm run screens -- compare <name> <name>` |

A bundle is `js/main.js` and `css/main.css`, plus `js/main.js.LICENSE.txt` in the release build and `css/main.css.map`
in the development build. The stylesheet goes through less-loader and webpack's CSS support only, with `url()` left as
written. Only the JavaScript is minified.

- Every build script first runs `npm run check`, which generates the host API client and then type-checks with `tsc`:
  the sources and the unit tests, then the window tests. webpack only transpiles (ts-loader in `transpileOnly`).
  `watch:UI` and `serve:UI` check once, at startup.
- `web/wwwroot` holds the static files that ship with the bundle (`index.html`, icons, fonts, images). Git ignores the
  `js` and `css` folders that the development build adds there, and `artifacts/web` at the repository root, where
  webpack writes without `--output-path`.

The page starts in `web/main.ts`, the same way in the application window and in a browser:

- It reads the API address and token from `window.bravoHost`, which whoever serves the page sets before any script
  runs: the webview ([architecture](../docs/architecture.md#choices)) or the development server. There is no global
  configuration object and no code path that depends on where the page runs.
- `start` requests application data, options, policies and telemetry settings, then creates the controllers in order.
  Modules import them from `main.ts`, so a value a module needs at load time, not call time, does not exist yet.
- If the start fails at any point, `showStartFailure` (`web/view/start-failure.ts`) replaces the page. It has no
  options to read the language from, so it uses the browser language and takes its two strings from the locale that
  `findLocale` returns for it.
- `HostEvents` (`web/controllers/host-events.ts`) reads the host events; handle a new kind of event there. The page
  has no message channel with the window.
- The options dialog renders each option with `Renderer.Options.render` (`web/helpers/renderer.ts`). An option that
  asks for confirmation before it changes, through `onBeforeChange`, reverts to its previous value when the answer is
  no or the question fails. The code that asks tells the user why.

## Host API client

- The client is generated, not hand-written. `npm run check` runs [Orval](https://orval.dev) (`orval.config.mjs`),
  which reads `src/Bravo.Api/openapi.json` and writes `web/generated/bravo.ts`: one function per route, named after
  its operation ID, plus the request and response types. Git ignores the folder; a clean clone builds with no other
  step. `package.json` pins Orval to an exact version, because another version can generate a different client.
- An API change reaches the web UI through the document: regenerate it ([API](../AGENTS.md#api)) and build. The type
  check flags every call that no longer fits.
- Every generated function calls the host through `hostFetch` (`web/controllers/host-fetch.ts`), which adds the
  address and the token, passes on the caller's `AbortSignal`, and throws a `HostProblem` for an error response.
- A failed call is an `AppError` (`web/model/exceptions.ts`), created by `AppError.InitFromCallError`. For an error
  response, `web/model/problem-texts.ts` maps the problem code to the text; the table is typed by the generated
  client's codes. A 409 response, an error a use case anticipated, is shown by its code; any other by its status.
- `Host` (`web/controllers/host.ts`) stays the only module the rest of the web UI calls. A method moved to the client
  uses `apiClientCall` and returns what the client returns: a value keeps its generated type and the host's names, and
  nothing converts a name into a number. When a feature moves, generated enums replace the web UI copies.
- A `Host` method that needs the Power BI service account goes through `callWithSignIn` instead: it waits for the
  startup sign-in (`Auth.startupSignIn`) and, on `SignInRequired`, has the user sign in and retries once. No other
  code opens the sign-in dialog for a failed call. The host owns the sign-in; `Auth` (`web/controllers/auth.ts`)
  remembers the last account in page storage and signs it in silently at the next start.
- The code calls a semantic model `SemanticModel`. The UI texts, their string keys and the CSS classes still say
  "dataset": they were not renamed with the code.

## Unit tests

The unit tests are in `web/tests`, each at the path of the module it tests. They run on [Vitest](https://vitest.dev)
in jsdom, a simulated browser:

- They cover the modules that read the API contract (`host-fetch`, `host-events`, `host`, `auth`, the host log records
  in `logger`, the errors and their text table) and the page startup: telemetry (with the Application Insights SDK and
  a test request object in place of `XMLHttpRequest`), the sidebar, the theme and the start-failure page. They also
  pin the feature flag values in `model/tabular.ts`, which are exchanged with the host, and the text that
  `sanitize-html` leaves of a name. No other view has a unit test: the window tests cover the page in a real engine.
- `main.ts` starts the whole page when it loads, so a test replaces it (`vi.mock`) with the stubs in
  `tests/main-mock.ts`, and mocks the generated client where the test responds in place of the host.
- Tests of timed behavior, such as the waits in `host-events`, advance the clock themselves (`vi.useFakeTimers`).
- Vite reads the sources for the tests and only partly transforms TypeScript namespaces. A namespace that exports a
  variable (`export var`, `export let`) produces a warning on every run, and the variable is not exported. The other
  namespaces and the enums in this code behave as they do under webpack.
- The tests are in the `tsconfig.json` program with the sources, so `npm run check` and every build type-check them.

## Window tests

The window tests are in `web/window-tests`, one `*.spec.ts` file per part of the page. They run on
[Playwright Test](https://playwright.dev) against the application window:

- **Prerequisites.** The tests start the built `artifacts/bin/Bravo.Desktop/release/Bravo.exe`, which shows the
  development bundle that its build copied next to it. Run `npm run build:UI` in `web/`, then
  `dotnet build src/Bravo.Desktop -c Release` at the repository root; a test that finds either one missing fails and
  prints both commands. The tests need Windows and the WebView2 runtime but no Playwright browser:
  `npx playwright install` is not needed.
- **Fixture.** `window-tests/bravo.ts` starts the application for each test with a new temporary data folder
  (`--dev-data-folder`) for its settings and webview profile, and with the DevTools protocol on a port that the engine
  chooses: the application has no option for it. It waits until the engine lists the page and attaches with
  `connectOverCDP`, because Playwright is not notified of a page that appears later. It then waits until Playwright
  reports the page at its address, which the engine lists before the page commits it, sets the page size to 1280×800,
  removes the light color scheme that Playwright applies by default so that the page follows the window, and waits for
  the page to start. At the end it closes the window as a user would, expects exit code 0, waits for that folder's
  webview processes to exit, and removes the folder.
- **Fixture options.** `updateFeed`: the application reads the update feed from a test server
  (`window-tests/update-feed.ts`) through `--dev-update-feed`: by default the 1.0.14 feed, older than any build. Set
  another feed, or `null` for none. `settingsFile`: the settings file, written to the data folder before the start;
  `bravo.readSettingsFile()` reads it back. `proxyServer`, in place of `settingsFile`: the settings name a loopback
  test proxy (`window-tests/test-proxy.ts`) that answers every request with the update feed or asks for credentials.
  `bravo.proxy` has its address and the addresses it was asked for; proxy environment variables of the test run, such
  as `HTTP_PROXY`, do not reach the application. `policies`: policy values by name, written to the test's own key
  under `HKEY_CURRENT_USER\Software\Bravo.Tests`, read through `--dev-policy-key` and removed at the end
  (`window-tests/policy-key.ts`). `telemetry`: the application sends its telemetry (`--dev-telemetry-endpoint`) to a
  loopback test endpoint (`window-tests/test-ingestion.ts`) that accepts every item and keeps it in `bravo.ingestion`;
  otherwise it sends none.
- **DevTools port.** `window-tests/webview-settings.ts` gives the webview the browser argument that opens the DevTools
  protocol, and the run logs where the argument comes from. A non-elevated process passes it in the WebView2
  environment variable `WEBVIEW2_ADDITIONAL_BROWSER_ARGUMENTS`, which the webview of an elevated process (integrity
  level High, `S-1-16-12288` in `whoami /groups`) ignores. The GitHub Actions hosted runner is elevated: when
  `GITHUB_ACTIONS` is `true`, the fixture writes the same value as the machine policy `AdditionalBrowserArguments` for
  `Bravo.exe`, under `HKLM\SOFTWARE\Policies\Microsoft\Edge\WebView2`, and removes it after each test and in
  `window-tests/global-teardown.ts`. It fails, replacing nothing, if a `Bravo.exe` value is already there, and it
  writes nothing and fails in any other elevated terminal.
- **One test at a time.** The application is single-instance, so one test runs at a time (`workers: 1`), and never
  while `dotnet test` runs: some host tests start the same executable. A development build that is already running
  takes over the start of a test, which fails and says to close it. The installed application does not interfere.
- **Secrets.** A test reads the page's requests without their headers and never reads the host token.
- **Coverage.** `start.spec.ts`: the page start. `options.spec.ts`: the theme and the diagnostic level, through the
  dialog helpers in `options.ts`. `features.spec.ts`: a feature with no route yet. `activation.spec.ts`: a second
  start with the Power BI Desktop arguments, and the report it opens. `reports.spec.ts`: the Power BI Desktop reports
  in the Connect dialog, a failed report list, a file opened with Browse. `updates.spec.ts`: a newer release in the
  update feed and its download; a failed check with the host's record in the diagnostics pane. `settings.spec.ts`: the
  1.0.14 settings file and an unreadable one. `policies.spec.ts`: policies that lock the options and turn the update
  check off and on. `proxy.spec.ts`: the user's proxy server and its credentials. `telemetry.spec.ts`: the page's
  telemetry, its switch, the policy that turns it off. `sign-in.spec.ts`: the Power BI service sign-in, the semantic
  models in the Connect dialog, a second start with a Power BI service server.
- **Requests the host must not handle.** Before the action that sends such a request, a test calls a fixture method
  that fulfills it in place of the host, with `page.route`. No other test sets a route: while a page has one,
  Playwright answers every CORS preflight request and disables the cache.
  - Clicking a link: `bravo.answerBrowserRequests()` fulfills `POST /browser/open` and keeps the addresses in
    `bravo.openedInBrowser`, so no test opens the machine's browser.
  - Asking for the proxy credentials or forgetting them: `bravo.answerProxyCredentialRequests(entered)` fulfills both
    requests, the first as a user who entered credentials or who did not, so no test shows the Windows credential
    dialog or deletes from the machine's Credential Manager.
  - A known or failed report list: `bravo.answerReportRequests(reports)` or
    `bravo.answerReportRequestsWithProblem(code)`. The host would list the reports open on that computer.
  - Clicking Browse: `bravo.answerFileRequests(path)` and, for `POST /power-bi/desktop/reports/open`, a method such as
    `bravo.answerOpenReportRequests(report)`. The host would show the Windows file-open dialog and start Power BI
    Desktop.
  - Entering an email address in the sign-in dialog: `bravo.mockSignIn(account)` or `bravo.mockSignInFailure(code)`
    fulfills the environment discovery, both sign-in requests, the sign-out and the picture, and
    `bravo.mockSemanticModels(models)` the model list. No test signs in: the host would call the Power BI service and
    Microsoft Entra ID and show the Windows sign-in window. A request for the semantic models that no test fulfills
    gets `SignInRequired` from the host, which has no account and sends no request of its own.
- **Waiting.** A test waits for an event or a page state, never for a fixed time. Two tests wait to show that nothing
  else happens: the start test for 12 seconds, longer than the 10-second Power BI Desktop reports timer, and the
  telemetry-off policy test for 20 seconds, longer than the 15 seconds after which the page sends what it tracked. The
  first page start ends before the start test can attach, so it reloads the page and observes that start.
- **Language.** A test that reads page text reads the English text, which the page shows on an English Windows.
- **Failures.** No retries: a test that fails intermittently is a defect. A failed test keeps its trace and a
  screenshot in `artifacts/window-tests/results`, also during startup once Playwright has attached. A failed start
  also keeps `page-start`, the page's console messages and requests since navigation started, and the host log files.
  The fixture traces the page itself, because Playwright Test traces only the contexts it creates, not one it attached
  to. A trace contains the request headers, and so the host token of that test, whose process has exited.
- **Configuration.** `playwright.config.ts` picks up only the `*.spec.ts` files in `window-tests`, and Vitest only the
  `*.test.ts` files in `tests`. The window tests run in Node.js and, with the configuration, form a separate program,
  `window-tests/tsconfig.json`, with the Node.js types, which the sources do not get.

The window screenshots compare two builds of the bundle byte for byte. The command that takes and compares them is not
a window test: neither `npm run test:window` nor CI runs it.

- `window-tests/take-screens.ts` takes them with the test fixture, one application per theme (Dark and Light): the
  welcome page, each options section, the page of a feature with no route yet, and that page with the diagnostics pane
  open, times written as `00:00:00`. It waits for the fonts and two engine frames before each screenshot.
- `playwright.screens.config.ts` is the window-test configuration for that file alone; a failed run keeps its trace in
  `artifacts/window-tests/screens-results`. `window-tests/screens.mts`, which Node.js runs directly, is the command:
  `take` replaces `artifacts/screens/<name>` and runs Playwright Test with that configuration; `compare` names each
  screenshot that differs or that only one set has, and exits with 1 if there is one, 2 if it cannot compare.
- Rendering varies by machine: compare two sets only when the same machine took both, one right after the other. No
  screenshot is committed to the repository.

To run the web UI in a browser against a real host:

1. In `web/`, run `npm run serve:host` and wait for the main window and the line "The host is ready". A development
   build that is already running takes over this start, so close it first.
2. In a second terminal, in `web/`, run `npm run serve:UI`.
3. Open `http://127.0.0.1:8098` in Chrome or Edge. After restarting the host, reload the page.
