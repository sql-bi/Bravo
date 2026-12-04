# Bravo: backlog

Next ID: B-94

The open work toward 1.1.0, in the order to take it.
Status: `[ ]` to do, `[~]` in progress, `[-]` dropped (say why). A finished item is removed.

Each entry has a code, `B-` and a number from a single counter. A new entry takes `Next ID`, which then
increases by one. Codes never change and are never reused. An entry keeps its code from the earlier per-area
series in brackets. Other codes of that series, such as `H-08` or `D-01`, name finished work in the git
history.

An item is a component. Its entry gives the starting hypothesis and what to explore before the design. Neither
is a decision. One component is in progress at a time. A stage closes when its exit criterion can be checked
on `develop-vnext`.

## Now

As of 2026-12-04, stages T3 Distribution, T4 Cross-cutting services and T5 Access to models have no open
items. Still open toward 1.1.0, in file order: the three remaining T2 items, which cover the web UI build and
tests, then T6 and T7.

- The rest of the T5 exit, a real account that signs in and a model opened from the service, is checked by
  hand ([architecture](architecture.md#checked-by-hand)) and with B-13.
- The first signed preview, which is the T3 exit and where the T4 exit is checked, waits for the maintainer:
  the signing identity and the four repository variables.
- Telemetry goes to the 1.0.x instrumentation key until the maintainer provides the connection string of its
  resource.

## Next

### T2 Skeleton

Exit: the new executable starts, a second start activates the first, and it shows the current user interface
and opens the options through the new API and the generated client.

- [ ] B-57 A development build of the web UI that skips the minimizer. Today
  `optimization.minimize: { css: false }` in `web/webpack.config.js` enables the minimizer in every mode: in
  webpack 5.112.2 an options object implies `minimize: true`, so a development build also minifies
  `web/wwwroot/js/main.js`. Hypothesis: set the object in production mode only. Done when a development build
  no longer runs the minimizer and the release bundle is byte-for-byte identical. Also: the rules with
  `extractSourceMap: true` for `.js` files and `fullySpecified: false` for `.mjs` files have no stated
  purpose. Find what needs each rule, then explain it in a comment or remove the rule.
- [ ] B-60 Check the window test fixture's assumptions about Playwright against the installed version.
  `web/window-tests/bravo.ts` has code for three behaviors, listed below, that the Playwright documentation
  does not state. The Playwright 1.65.1 source casts doubt on the first two. Hypothesis: probe each
  behavior, remove the code whose reason does not hold, and state each confirmed reason in a comment.
  Also: `testMatch` in `web/playwright.config.ts` has no effect, because `testDir` is `window-tests`. Also:
  `web/AGENTS.md` states the first two behaviors as facts, and says that a Vitest run warns about a TypeScript
  namespace that exports a variable, which Vitest 5.1.0 does not do. Correct or remove these statements with
  the results.
  - Playwright Test records no trace for a browser context attached with `connectOverCDP`, so the fixture
    records its own and the `trace` option is off.
  - Playwright does not report a page created after it attaches, so the fixture waits for the page target
    before `connectOverCDP` (`hasPage`).
  - `browser.close()` on the attached browser ends the WebView2 processes, so the fixture disconnects only
    after `Bravo.exe` has exited.
- [ ] B-61 Web UI test titles and window test fixture messages in plain technical English. They are code, so
  the item that rewrote the comments in these files left them unchanged. Examples: the title "is told at the
  start and by the update check of the options" and the message "The webview of Bravo.exe gets the DevTools
  port from...". To decide first: whether a test title changes at all.

### T3 Distribution

Exit: GitHub Actions produces a signed, installable preview with release notes. Installed over 1.0.14, it
keeps the four guarantees for 1.0.x users ([AGENTS.md](../AGENTS.md#code)).

No open items.

### T4 Cross-cutting services

Exit: in the installed preview, settings are migrated, policies are honored, logs are visible, and a crash
produces a report.

No open items.

### T5 Access to models

Exit: sign-in, the lists of reports and datasets, and a model opened from Power BI Desktop and from the
service.

No open items.

### T6 Features

Exit, for each feature: the same results as `main` on the sample models, and its row of the manual checks
ticked.

- [ ] B-13 (was F-01) Analyze Model.
  - From B-11: its route is the first to open a model, which the T5 exit requires. Its use case opens the
    tabular session on a `DesktopReportTarget` with the server name and database name of the web UI document.
  - The session gets what a feature needs beyond the Tabular Object Model: a query connection, with the
    `Microsoft.AnalysisServices.AdomdClient` package at the `Microsoft.AnalysisServices` version; cancellation
    of a running command, which the library does on a second connection (`Server.CancelCommand`,
    `AdomdCommand.Cancel`); and a save that a test can replace, because on a model without an engine
    `Model.SaveChanges` throws and `Model.HasLocalChanges` stays false.
  - The orphan check in `web/controllers/sheet.ts` compares `model.compatibilityMode` with the number 2, but
    the host writes an enum as its name.
  - With the route, also prove through `Bravo.exe` that the library uses the proxy and that its request has
    no `traceparent` header: an activation with `--server=http://...` and a proxy in the settings file
    (`BravoWithApi`). The window tests need a model without an engine.
  - From B-12: its route is also the first caller of `SemanticModelTarget`, which identifies a semantic model
    by its ID. The web UI looks the model up in the list before it sends the request
    (`Host.validateSemanticModelConnection`).
  - From B-12: a semantic model without an XMLA endpoint (`SemanticModelAccess.ServiceOnly`) is listed as
    supported, but `SemanticModelConnection` refuses it. 1.0.x reads such a model over a query connection
    only, at the service address, and the session has no query connection before this item.
  - From B-12, checked on a real tenant on 2026-12-04 with a standalone probe that makes the same library
    calls, not through `Bravo.exe`: the broker signs in from a thread-pool thread and signs in silently at the
    next start; a session on an XMLA endpoint model connects in 2 to 5 seconds, so the 60-second connect
    time-out is ample; `Databases.Find` finds the model by its service ID. A token that the service rejects
    fails in about 0.3 seconds with status 403 while the client library resolves the workspace: a
    `ConnectionException` that wraps a `WebException`, with no `HttpRequestException` inside, so
    `TabularConnectionFailure` reports `ModelConnectionFailed`. To decide: whether a 401 or 403 from the
    service gets an error of its own.
  - From B-12, still to check on a real tenant: the same through `Bravo.exe`; the new token after the first
    expires; a model with a live connection to an on-premises server; whether the client library can show its
    own window when the service rejects the token (the probe's call returned at once). One silent sign-in
    failed with `failed_to_acquire_token_silently_from_broker` right after the first sign-in on the computer
    and did not happen again; the cause is unknown.
  - From B-12, two code-review findings to check with the real Windows broker before changing the code:
    - A network failure inside the broker. `MsalErrorMapper.ToSignInAttempt` treats only the host's own HTTP
      errors and `request_timeout` as network failures. If the broker reports a network error of its own
      without a Microsoft Entra ID error number, such as `network_not_available`, the sign-in falls back to
      the system browser and can wait for the five-minute timeout instead of failing at once. Check which
      error code the sign-in library throws when the broker is offline.
    - A silent sign-in after a sign-out. `MsalCredential.SignOutAsync` removes accounts only through the
      client of the method that signed in, and stops at the first account it can't remove. Check whether an
      account that signed in through the system browser, and that the broker also knows, still signs in
      silently after a sign-out.
  - From B-12: when a second start opens a model with an ID that is not in the list, its sheet keeps the
    default name. `Doc.sync` sets the name from the list once the model is read.
  - From B-12, to decide: where the rule "can the application open this model" lives.
    `SemanticModel.ConnectionMode` in `Bravo.Core` reports every model as supported except one on Azure
    Analysis Services. `SemanticModelConnection` in `Bravo.Platform.Windows` then refuses three more cases: an
    XMLA model without a workspace name, an on-premises model whose connection string has no server or
    database, and an on-premises model whose server is a cloud service. Hypothesis: one rule in `Bravo.Core`,
    next to `ConnectionMode`, used by both the list and the connection. `SemanticModelConnection` calls no
    Windows API.
  - From B-12, to decide: whether the web UI still looks the model up before each read.
    `Host.validateSemanticModelConnection` requests the whole list, which costs two Power BI requests, and
    repeats the checks that `SemanticModelCatalog.GetAsync` and `SemanticModelConnection` make in the host
    with their own error codes. A second start lists the models twice: in `HostEvents.openSemanticModel`, and
    again when the sheet loads. Hypothesis: the host owns the refusal, and the web UI takes only the model's
    name from the list.
- [ ] B-14 (was F-02) Format DAX. From B-6: its requests go through an `IHttpClientFactory` client, which has
  the proxy and the failure error codes.
- [ ] B-15 (was F-03) Export Data. The export is the first operation that reports progress: its own resource,
  created, read and canceled through its routes.
- [ ] B-16 (was F-04) Manage Dates. To decide: where the date templates live; `README.md` links to them at
  their path on `main`. From B-5: `GET /policies` reads and returns the `BuiltInTemplatesEnabled` policy, which
  has no ADMX template, as in 1.0.x. Add it to `bravo.admx` with the feature, in a new revision of the
  templates.
- [ ] B-17 (was F-05) Template Development. From B-5: `GET /policies` reads and returns the policies
  `CustomTemplatesEnabled` and `CustomTemplatesOrganizationRepositoryPath`, the folder exactly as the
  administrator wrote it. The page locks the option of the first policy. The folder policy has no ADMX
  template, as in 1.0.x: add it to `bravo.admx` with the feature, in a new revision of the templates.
  The published Visual Studio Code extension (`sql-bi/BravoTemplateEditor` 1.0.1, commit `31e4793`) must keep
  working unchanged. It expects this from the host:
  - It finds the host only through `bravo-config.json` at the root of the workspace folder: a JSON object with
    `address`, an absolute `http://` URL with no trailing slash, and `token`, both names in lower case. Bravo
    writes both values when the user presses "Edit" on a template workspace.
  - Every request carries the bare token as the `Authorization` header value, with no scheme, and
    `Content-Type: application/json`, even on a GET. The host must listen on TCP on loopback.
  - It calls four routes: `GET /TemplateDevelopment/GetReports`, `POST /TemplateDevelopment/GetModel`,
    `POST /TemplateDevelopment/GetPreviewChanges` and
    `GET /TemplateDevelopment/PBIDesktopOpenPBIX?path=<pbix>&waitForStarted=true`. Only the Bravo user
    interface calls the other seven routes of the group.
  - It waits 60 seconds for a response, which is JSON. An error is a ProblemDetails body. Statuses 401, 403,
    404 and 408 tell the extension that it is not connected.
  - `GetReports` and `PBIDesktopOpenPBIX` return a Power BI Desktop report, and `GetModel` receives one, in
    the 1.0.x JSON, where the connection mode is a number. `GET /power-bi/desktop/reports` writes it as a
    name.
  - In the API, its routes are a group that does not change. Its token is a second authentication scheme,
    read from a header without a scheme name and accepted by that group only: the API fallback policy names
    only the user interface scheme. To decide: which token the routes that the user interface also calls
    accept, and the status of an expected use-case error, which is 409 elsewhere.
  - From B-11: `GetModel` and `GetPreviewChanges` receive a report from the extension and open its model
    through `ITabularSessionFactory`, which refuses a server that the host does not know
    (`DesktopReportDataSource.Resolve`).
  - From B-66: `PBIDesktopOpenPBIX` calls `DesktopReportOpening` with its path, the use case of
    `POST /power-bi/desktop/reports/open`. It waits up to five minutes, as in 1.0.x, and the extension stops
    waiting after 60 seconds.
- [ ] B-36 The help dialog videos. A feature's help dialog shows its video in a Vimeo player frame
  (`player.vimeo.com`, `web/view/help-dialog.ts`), as 1.0.x does. The webview cancels a frame navigation
  outside the page origin (`WebViewHost.OnFrameNavigationStarting`), so the video does not start. Hypothesis:
  either the frame may navigate to the player only, with the permissions it requests (autoplay, fullscreen),
  or the video opens in the user's default browser. The maintainer expects the player to stay in the webview:
  guidance for the design, not yet a decision. Explore: what an embedded player needs from the engine
  (storage and cookies of another origin, permissions), and what the window tests can prove without network
  access.
  From B-6 and B-9: the webview gets the user's proxy as it applies to the telemetry endpoint, the only
  outside server that the page calls today, and gives the user's credentials only to the proxy that the
  settings select for that endpoint. A player in the webview diverges from the settings in two cases:
  - With a Custom proxy whose exclusions cover the endpoint and not the player, the player goes direct. In the
    opposite case, the player goes through the proxy despite its exclusion.
  - With a system proxy script that sends the player to another proxy, that proxy's credential request is
    canceled.

  So a player in the webview needs two changes to `WebViewProxy`:
  - The engine gets the Custom proxy exclusions, not a single choice computed for the telemetry endpoint. Its
    bypass list has no regular expressions: translating the exclusions is part of the design.
  - Credentials go to every proxy that Bravo uses and not to whoever asks, because a site can also ask for
    Basic: to none with None, to the proxy address with Custom, to the Windows proxy with System and a fixed
    proxy. With System and a script, the request names the proxy that asks and not the destination: this case
    is to decide.

### T7 Replacement of `main`

Exit: manual checks complete and a preview tried in the field; the final pull request merged with a merge
commit; `v1.1.0` released from GitHub Actions and announced by the feed; old branches and pull requests
removed; the Azure DevOps project retired; dependency updates configured again.

- [ ] B-31 The release from `main`. After the final merge, the release moves to another branch:
  - The federated credential of the signing identity names a branch, so `main` gets one and the
    `develop-vnext` credential is removed.
  - `release.yml` is then started from the GitHub button.
  - The first stable release needs its update feed uploaded to the two containers.
  - The Azure DevOps pipeline and its client secret are retired with the project.
  - Dependency updates cover the tool manifest `.config/dotnet-tools.json`, the `Nerdbank.GitVersioning`
    package and the actions of the two workflows.

## Later

After 1.1.0.

- B-1 (was H-09) TypeScript 7, the native compiler. Not before TypeScript 7.1 and ts-loader 10 are released:
  7.0 has no API, 7.1 has a new one, and ts-loader 10 requires it. Hypothesis: the native `tsc` checks the
  types, and ts-loader 10 transpiles.
- B-18 Rewrite the TypeScript user interface.
- B-19 Strict type checking of the user interface, if the rewrite does not come first. With TypeScript 6.0.3,
  `strict` reports 540 errors, about 370 of them for `null` and `undefined`, and each needs a judgment about
  behavior.
- B-20 Manage Calendars.
- B-21 Move the Visual Studio Code extension for templates into this repository.
- B-22 A cross-platform shell.
- B-23 WinGet (#898). A manifest identifies the four packages by installation context. Their product code
  changes with every build; their UpgradeCode never does.
- B-24 The Microsoft Store, which also accepts a signed Windows Installer package that installs silently.
- B-25 WiX 7, once its maintenance fee is settled.
- B-26 An application command that registers Bravo as a Power BI Desktop external tool for a per-user
  installation, and asks for administrator rights. The packages' custom action library writes the file and
  runs only inside Windows Installer, so what the application starts is part of the item.
- B-27 An upgrade that stays in the installed version's folder. Today a package installs to its default
  folder unless `INSTALLFOLDER` is given, as 1.0.x does.
- B-28 A PNG image as the icon of the external tool registration. Today it is the 1.0.x image, an icon file
  with the media type `image/png`. To check in Power BI Desktop.
- B-32 A provenance attestation for the files of a release
  ([artifact attestations](https://docs.github.com/en/actions/concepts/security/artifact-attestations)), which
  ties each file to the commit and the run that built it.
- B-33 The product name in a package signature. Windows shows the signature description when a package asks
  for administrator rights, and the 1.0.x signature has none.
- B-34 Window size and position kept from one start to the next. Neither 1.0.x nor 1.1.0 keeps them.
- B-35 Remove the 1.0.x webview profile, `%LOCALAPPDATA%\Bravo\.temp`, after an upgrade. Nothing reads it,
  and it stays until uninstalling the package removes the data folder.
- B-37 Policy templates in the user interface languages. Today they are in English only, as in 1.0.x.
- B-38 Policies for the options that have none, such as the proxy and the diagnostic level. The page already
  locks an option by name.
- B-39 Read the policies inside the Group Policy critical section
  ([`EnterCriticalPolicySection`](https://learn.microsoft.com/windows/win32/api/userenv/nf-userenv-entercriticalpolicysection)),
  as Microsoft documents for an application that reads several policy entries: no Group Policy refresh then
  changes them while startup reads them. To weigh: the section can block startup for up to 10 minutes.
- B-40 Local Network Access in the webview ([announcement
  126](https://github.com/MicrosoftEdge/WebView2Announcements/issues/126)). Not before a stable WebView2 SDK
  has the permission from the announcement; a prerelease SDK has it. The page calls the host on the loopback
  address, so the application then grants that permission to the page origin. Until then, the engine prompts
  for a permission that the application does not know, from a later runtime or SDK.
  Measured with the checks enabled by feature flags: the page's request waits, without reaching the host, on
  an engine prompt with Block and Allow; the application gets no permission request; the user's answer is
  kept in the profile. In a probe outside the application, a grant through the DevTools protocol
  (`Browser.grantPermissions`) made the same request succeed. To watch: a runtime that enables the checks
  before the application grants the permission.
- B-41 A connection test: the user asks the application whether it can reach the sites it needs, and sees,
  for each site, the proxy server on the path and why the site did not respond. A first version, a host route
  and a button in the proxy options, was removed before the first preview because its behavior did not
  convince the maintainer. It is at commit `5f8b931b`. To decide before it returns: which sites it tests
  (sign-in, the Power BI service, DAX Formatter, updates, telemetry) and in which cloud; whether it tests the
  options on screen or the saved ones; how long the user waits for a site that does not respond.
- B-42 A command that opens the log folder, in the diagnostics pane or in the options. Today the user finds
  `%LOCALAPPDATA%\Bravo\Logs` by hand.
- B-43 A notice at the next start after a run that did not end. A stack overflow, `FailFast`, a native crash
  and a hang leave no report and no end in the run's log.
- B-44 Restart the application after a crash, when the user asks for it in the crash reporter dialog.
- B-45 A watchdog for the UI thread that records a hang with its stack. Today Windows shows that the
  application is not responding, and the log has nothing about it.
- B-46 Telemetry of the host, the crash reporter and the custom action library (`src/Bravo.Setup`) on a
  supported SDK. All three use the classic Application Insights SDK, whose support ends on 2027-03-31
  ([classic API](https://learn.microsoft.com/previous-versions/azure/azure-monitor/app/classic-api)).
  Hypothesis: OpenTelemetry with the Azure Monitor exporter. Explore: an offline store and the end of a run,
  which the classic channel handles today and the exporter keeps in its own folder for 48 hours
  ([offline storage](https://learn.microsoft.com/azure/azure-monitor/app/opentelemetry-configuration#offline-storage-and-automatic-retries));
  the same names and values in the resource; what the exporter needs on .NET Framework 4.6.2, the target of
  the custom action library. Ahead-of-time compilation does not concern the host. Also the page's SDK,
  `@microsoft/applicationinsights-web` 2.8.18: version 3 has been available since 2023, and Microsoft requires
  an update when a newer GA version has been available for more than a year
  ([support guidance](https://learn.microsoft.com/troubleshoot/azure/azure-monitor/app-insights/telemetry/sdk-support-guidance)).
- B-67 A report's name from the
  [Power BI Desktop Bridge](https://learn.microsoft.com/power-bi/developer/agentic/power-bi-desktop-bridge-overview).
  Each Power BI Desktop instance serves a named pipe, `pbi-desktop-bridge-<process ID>`, whose method
  `application.state.get/v1` returns the path of the open file. Today the name is the main window title
  (`PowerBIDesktopWindowTitle`), which has no documented format: a report that was never saved has the name
  that Power BI Desktop gives it in its language, and a file opened read-only keeps that marker in its name.
  The title stays as the fallback: a user option and a policy turn the bridge off, and Microsoft names no
  first version that has it. From B-66: `DesktopReportOpening` recognizes the report of the
  file it opened by the name in the title; the bridge's path would match it exactly.
- B-68 A package test for `RollbackExternalTool`, the rollback custom action that deletes the external tool
  registration file when an installation fails (`installer/Package.wxs`). No test runs it. Done when a package
  test makes an installation fail after `RegisterExternalTool`, both from scratch and over 1.0.14, and finds
  no registration file.
- B-69 Whether a telemetry event that is still being sent delays an installation or an uninstall past the
  5-second time-out (`CustomActions.s_sendTimeout`). `InstallationTelemetry.Send` returns after the time-out
  and leaves the send running, for example in a PAC script that does not return. Its comment says that the
  send ends with the custom action process. Not verified: whether SfxCA, which unloads the library's AppDomain
  before that process ends, waits for the send. Done when a package test with a PAC script that does not
  return measures the installation time.
- B-70 `RemoveUserData` with a path of 260 characters or more in the data folder. In the AppDomain where SfxCA
  runs the library, .NET Framework applies the legacy path length limit, so `Directory.Delete` in
  `UserDataFolder.Remove` fails on such a path, and the uninstall leaves all or part of the data folder
  (`Return="ignore"`). Done when a test removes a data folder that contains such a path.
- B-71 The signature of `Bravo.Setup.dll`, the managed assembly inside `Bravo.Setup.CA.dll`. The build signs
  only the packed file (`BuildSetupLibrary` in `installer/Stage.targets`). To decide: whether to sign the
  assembly before DTF packs it.
- B-72 WebView2 processes that outlive the application. Sometimes `msedgewebview2.exe` processes of a run's
  user data folder are still running after `Bravo.exe` has exited, and the test fails.
  - Window tests: the fixture reports "processes of the webview still ran 10 seconds after Bravo.exe ended",
    in 1 of 10 local runs of the suite, in three consecutive tests on one runner of CI run 46933149350, and
    in one test each of CI runs 47334603375 and 47347999371.
  - Package tests: the message is "The processes of the webview did not end in 30 seconds", in CI runs
    44508953821, 44746689289, 44781322402 and 47358472417.
  - Seen once in the package tests, and not known to be the same problem: `Bravo.exe` itself did not exit
    within 15 seconds after its window was closed (run 46935447903).
  - Seen once in the package tests, and not known to be the same problem: the installed `Bravo.exe` kept
    running but did not show its window within 60 seconds on its first start (run 47355911502). The next
    run of the same commit started it normally, and the same package files start in under a second on a
    development computer.

  Not known: whether WebView2 or the application keeps the processes alive. Explore: which processes they are
  (browser, renderer, GPU, utility), whether they end later by themselves, and how the application closes its
  WebView2 control before it exits. Done when the cause is found and removed: a longer wait is not a fix.
- B-73 Remove the webview browser argument `--disable-features=TcpPortRandomizationWin` (`WebViewHost`) once
  the WebView2 Runtime that the application supports has a fix for [Chromium issue
  572515601](https://issues.chromium.org/issues/572515601). With the Chromium feature TcpPortRandomizationWin,
  about one in 17,000 TCP connections from the page to the loopback address fails with
  `net::ERR_NO_BUFFER_SPACE`, and a failed start request shows the start failure page. To watch: that issue,
  and whether Playwright removes the same argument
  ([PR 43605](https://github.com/microsoft/playwright/pull/43605)). Before the removal, measure the failures
  again on the new runtime, with and without the feature: the page in `Bravo.exe` opens about a million
  connections to loopback servers, each closed after its response, and counts the failures. The removal
  requires no more failures with the feature than without it. The client port test in `WebViewHostTests` is
  removed with the argument.
- B-74 The report list while an Analysis Services engine accepts a connection and then stops responding.
  `DesktopEngineProbe` connects with a one-second connect time-out, which ends the wait for a listener that
  accepts the TCP connection and never responds (`DesktopEngineProbeTests`). Not verified: whether a read has
  a limit once the connection is open. Without one, the list request never completes, and the web UI sends no
  other request while it waits. 1.0.x reads the engines the same way. Explore: the `Timeout` connection string
  property, and a list that leaves out an engine after its own time limit.
- B-76 A connect time-out shorter than one second for a tabular session. `TabularConnectionString.Create`
  writes the time-out in whole seconds, and the Analysis Services client library reads `Connect Timeout=0` as
  no limit, so a value such as 500 ms turns the time-out off. Both callers pass whole seconds today.
  Hypothesis: the method takes the seconds as an integer, or rejects a value below one second.
- B-77 A local engine named by an activation, when Windows cannot list the processes.
  `DesktopReportDataSource.Resolve` reads the Power BI Desktop instances for every server name of the form
  `localhost:<port>` before it checks the activated servers. A `Win32Exception` from that list fails the open
  with `ModelConnectionFailed`, even though the activation named the server. Hypothesis: a list that cannot be
  read counts as a list without that engine.
- B-78 The exception of a connection attempt that its caller abandoned. `TabularSessionFactory.OpenAsync`
  stops waiting when its request is canceled, and `DisposeWhenOpenAsync` handles only a `BravoException` from
  the attempt. Any other exception becomes an unobserved task exception, which the host logs later and without
  the request's trace ID. To decide with command cancellation (B-13): whether the factory logs it.
- B-79 A report's connection mode after the user opened it. The web UI checks the connection mode that the
  report had in the list when the user chose it (`Host.validateReportConnection`), and its sheet offers no
  retry. A report chosen while its engine did not respond within the `DesktopEngineProbe` connect time-out, or
  while Power BI Desktop was loading its file, shows the error for that mode until the user closes the sheet
  and opens the report again. 1.0.x does the same. Hypothesis: the web UI reads the report from the current
  list before it rejects, as it does for a semantic model (`Host.validateSemanticModelConnection`).
- B-80 Servers named by activations are never removed. `ActivatedServers` keeps the server and the database of
  every activation until the application exits, and the host connects to them for as long. To decide: whether
  an entry is removed when its document closes, which needs a signal from the web UI to the host.
- B-81 Another source for the semantic model list. `HttpSemanticModelSource` sends the two 1.0.x requests,
  which are not part of the documented Power BI REST API and can change without notice. A second source behind
  `ISemanticModelSource` can replace them. To decide when the service changes them: the documented REST API,
  which needs an application registration for the product and lists other models, or another request of the
  service.
- B-82 Guest accounts from another organization (Microsoft Entra B2B). 1.1.0 signs an account in to its own
  tenant and writes `myorg` in a workspace's XMLA address, as 1.0.x does. To do: sign in to the tenant of the
  organization that invited the guest, with that tenant's name in the address; and handle workspaces or models
  with the same name, which the address cannot tell apart.
- B-83 Semantic models with a live connection to Azure Analysis Services. The list marks them
  `UnsupportedAzureAnalysisServices`, and the web UI says why: their server takes an access token for a
  different resource than the Power BI service. To do: a second token for that resource, for the signed-in
  account.
- B-84 The word "dataset" in what the user reads: the texts in the 16 languages, the string keys and the CSS
  classes. The texts include "Datasets on powerbi.com" in the Connect dialog, which is also wrong for an
  account in another cloud (#557). Microsoft calls the content a semantic model
  ([rename](https://learn.microsoft.com/power-bi/connect-data/service-datasets-rename)), and so does the code
  since B-12. Remove `errorDatasetConnectionUnknown` with them: no connection mode produces that key anymore,
  and it is still in `strings.ts` and the 16 language files.
- B-85 Semantic models that the application lists but cannot use. `SemanticModelMapper` keeps the 1.0.x
  rules: it lists the model that a datamart generates (#490), and a model in DirectQuery mode, on which an
  application query fails (#491). To decide: which of them the list leaves out or marks, and with what reason.
- B-86 A second start with an XMLA endpoint address. The web UI finds the semantic model of a second start by
  the ID in `--database`, as 1.0.x does. A tool that passes `--server=powerbi://...` with the model name in
  `--database` gets a sheet that says the model is not in the list.
- B-87 A claims challenge from the Power BI service. Microsoft Entra ID can request a new sign-in through a
  service's response: status 401 with the claims to send
  ([claims challenge](https://learn.microsoft.com/entra/identity-platform/claims-challenge)). The sign-in
  already passes on the claims of a challenge that the sign-in library reports. A challenge in a Power BI
  service response becomes the error `ServiceRequestFailed`.
- B-88 The new B-12 texts in the other languages. The page shows them in English in every language:
  `errorDatasetNotFound`, `errorDatasetConnectionUnsupportedAzureAnalysisServices`, `errorServiceRequestFailed`,
  `errorSignInInProgress` and `errorSignInTimedOut`.
- B-89 One list of cloud server schemes. Four lists classify a server name by its scheme, and they differ:
  `SemanticModelConnection.s_cloudSchemes` (`powerbi://`, `pbiazure://`, `pbidedicated://`, `asazure://`,
  `link://`), `OnPremisesConnectionString.IsAzureAnalysisServices` (`asazure://`, `link://`),
  `DesktopReportDataSource.s_serviceSchemes` and `HostEvents.ServiceSchemes` in the web UI (`powerbi://`,
  `pbiazure://`, `asazure://`). As a result, `DesktopReportDataSource` accepts a `pbidedicated://` or
  `link://` server that an activation named, while `SemanticModelConnection` refuses the same server for a
  semantic model. Hypothesis: one classifier in `Bravo.Core` for the host, with the web UI list as the only
  copy. To decide: whether `DesktopReportDataSource` refuses the two extra schemes, which changes behavior.
- B-90 The access token requested twice at sign-in. `ServiceSignIn.CompleteSignInAsync` asks the credential
  for a token to look up the cluster, right after the sign-in returned one that `MsalSignInClient` discards.
  That is one extra silent token request per sign-in, including the one at every start. Hypothesis:
  `SignInAttempt.Succeeded` carries the token, which changes the `IEntraSignInClient` contract.
- B-91 `SignInAttempt` as a closed type hierarchy. Today it is one record with an `Outcome` and four nullable
  members, each valid for one outcome only, so callers check for null again
  (`ServiceSignIn.CompleteSignInAsync`, the tests). Hypothesis: one record per outcome, as
  `TabularSessionTarget` has one per kind of target.
- B-92 The sign-in prompt in `Auth` instead of `Host`. In the web UI, `Host.promptSignIn` reads and resets
  the account that `Auth` holds, chooses between signing that account in again and the sign-in dialog, and
  imports a view. Hypothesis: `Auth` gets one method that returns whether the user signed in, and
  `Host.callWithSignIn` keeps the wait and the single retry. Best done before B-13 to B-15 move more calls to
  `callWithSignIn`.
- B-93 Code-review findings left open when B-66 (Browse a `.pbix`) was integrated:
  - The `DesktopReportsListFailed` text says "Bravo tries again every few seconds". That is true for the
    Connect dialog's report list, but Browse doesn't retry: it fails on the list read before it starts Power
    BI Desktop.
  - The OpenAPI summary of `POST /power-bi/desktop/reports/open` doesn't mention `DesktopReportsListFailed`.
  - The first paragraph of `web/AGENTS.md` doesn't list Browse among the calls made through the generated
    client.
  - While it waits for the file, each poll probes the engines of the reports that were already open and
    discards the results. Skipping them changes `IDesktopReportSource`; to decide.
  - After a canceled Browse, a second Browse of the same file can't match the instance that is still loading
    it. 1.0.x behaves the same way.
  - Not yet checked by hand: a large model, where the title appears while the engine is still busy and a
    report with no database needs two reads; and an unrelated instance that closes on its splash screen
    during the wait, which ends the wait with no report.

## Open decisions

The design of the component that each one names answers it.

None is open.
