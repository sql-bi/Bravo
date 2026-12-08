# Main window and WebView2

The main window is a Windows Forms form that displays the web UI in a WebView2 control. This module contains
the form, the code that hosts WebView2 and handles its failures, the Windows Open dialog that lets the user
choose a file, and the launcher that opens a link in the default browser.

The design follows the WebView2 host of .NET MAUI's `BlazorWebView`
([source](https://github.com/dotnet/maui/blob/main/src/BlazorWebView/src/SharedSource/WebView2WebViewManager.cs)),
and the WebView2 documentation on
[process failures](https://learn.microsoft.com/microsoft-edge/webview2/concepts/process-related-events),
[threading](https://learn.microsoft.com/microsoft-edge/webview2/concepts/threading-model), and the
[user data folder](https://learn.microsoft.com/microsoft-edge/webview2/concepts/user-data-folder).

## How it works

`BravoApplicationBuilder` calls `AddWebView()` and `AddMainForm()`. `Run()` resolves `IMainForm` on the STA
thread, runs its message loop, and returns the exit code that the loop returns
([application host](application-host.md#host-and-main-form)).

| Type | Project | Description |
| --- | --- | --- |
| `IMainForm`, `MainForm` | `Bravo.Desktop` | The main window. It applies the theme, shows the message for a WebView2 failure, returns the exit code, and comes to the foreground when another start redirects its activation ([single instance](single-instance.md)) |
| `MainFormOptions` | `Bravo.Desktop` | Whether the title shows the version |
| `MainFormDispatcher` | `Bravo.Desktop` | Gives a service on another thread access to the form ([application host](application-host.md#host-and-main-form)) |
| `WebViewManager` | `Bravo.Desktop` | Creates the WebView2 control, serves the web UI, gives it the API address and token, restricts what it can do, and recovers from process failures |
| `WebViewOptions` | `Bravo.Desktop` | The user data folder, the web UI start page, the developer tools, and the recovery limit |
| `WebViewProxy` | `Bravo.Desktop` | Applies the application's proxy to WebView2 |
| `WebViewRecoveryLimiter` | `Bravo.Desktop` | Limits how many times the manager recovers within a time window |
| `WebViewFailure`, `WebViewFailedEventArgs` | `Bravo.Desktop` | The failures that end the application |
| `IFilePicker`, `FileType` | `Bravo.Core` | Lets the user pick a file of a type |
| `FilePicker` | `Bravo.Desktop` | The Windows Open dialog |
| `IBrowserLauncher`, `TrustedSites`, `EntraSignInSites` | `Bravo.Core` | Opens a page on a trusted site, or a sign-in page, in the default browser |
| `DefaultBrowserLauncher` | `Bravo.Platform.Windows` | Starts the browser through the Windows shell |
| `FilesEndpoints`, `ChooseFileRequest`, `ChosenFile` | `Bravo.Api` | `POST /files/choose` |
| `BrowserEndpoints`, `OpenInBrowserRequest` | `Bravo.Api` | `POST /browser/open` |

### Main form

Windows chooses the initial size of the form, and the form centers itself on the screen. The size and the
position aren't saved between runs.

The title is `Bravo for Power BI - v<version>`, and a development build appends `[development build]`. A user
can hide the version, for example before sharing the screen, by setting the `REG_DWORD` value
`applicationTitleVersionHidden` to 1 under `HKEY_CURRENT_USER\Software\SQLBI\Bravo`. Every released version
reads this value, and nothing writes it. A development build doesn't read it.

The form closes whenever it's asked to. It has no `FormClosing` handler, so it answers `WM_QUERYENDSESSION`
with `TRUE` and Windows Forms disposes it on `WM_ENDSESSION`, which ends the message loop
([application host](application-host.md#rules)). That also holds while the form shows the message for a
WebView2 failure.

### Theme

The `Theme` user setting is `Auto`, `Light`, or `Dark`. `Auto` follows the Windows app mode, which the form
reads from the `AppsUseLightTheme` registry value. Chromium reads the same value for `prefers-color-scheme`,
so the title bar and the web UI agree. `Application.SystemColorMode` isn't used, because Windows Forms reads
the app mode on Windows 11 only.

`MainForm.ApplyTheme` sets three things:

- The background color of the form and of the WebView2 control, to the background color of the web UI in
  that color scheme (`@window-back-color` and `@window-back-color-dark` in `web/css/colors.less`). The user
  therefore sees no other color before the web UI is rendered.
- The title bar, with the `DWMWA_USE_IMMERSIVE_DARK_MODE` window attribute
  ([Microsoft Learn](https://learn.microsoft.com/windows/win32/api/dwmapi/ne-dwmapi-dwmwindowattribute)),
  as Windows Forms itself does for its dark mode. Windows 10 doesn't redraw the title bar of a visible window
  when the attribute changes, so the form sends itself `WM_NCACTIVATE` twice there.
- The color scheme of the WebView2 profile (`CoreWebView2Profile.PreferredColorScheme`), which the web UI
  reads as `prefers-color-scheme`.

The form applies the theme before it's shown, again when its window handle is created, when the user
settings change (`IUserSettingsStore.Changed`), and when Windows reports a changed system setting
(`WM_SETTINGCHANGE`). The last two arrive on another thread or inside a sent message, so the form posts the
call to its UI thread.

### WebView2

The application uses the Evergreen WebView2 Runtime that is installed on the computer. `WebViewManager`
creates the environment and the control when the form is first shown, and keeps the control hidden until the
first navigation completes. It then shows the control and selects it, so that the web UI has the keyboard
focus. A development build can use another runtime, in the folder that `--dev-browser-executable-folder`
specifies.

- **User data folder.** `WebView2` in the data directory, which is `%LOCALAPPDATA%\Bravo\WebView2` for the
  installed application. It holds the browser profile, including what the web UI keeps in `localStorage`.
- **Origin.** WebView2 serves the `wwwroot` directory of the application under the virtual host name
  `bravo.invalid`, so the web UI always has the origin `https://bravo.invalid`
  (`WebViewManager.AppOrigin`). The API can't serve the web UI, because its port changes on every run and
  `localStorage` belongs to an origin. The `.invalid` top-level domain is reserved, and WebView2 resolves the
  name without a DNS lookup. Documents from other origins can't load the files
  (`CoreWebView2HostResourceAccessKind.Deny`). The builder adds the origin to the API's CORS policy.
- **Connection.** A script that WebView2 runs before any script of a document defines `window.bravoHost`
  with the members `address`, the API base URL, and `token`, the API token. The script defines the object
  only in a document in the app origin, and the object can't be replaced or changed. The development server
  in `web/` defines the same object when the web UI runs in a browser.
- **Navigation.** A navigation to another origin is canceled, in the main frame and in every frame. A request
  for a new window opens none, and every download is canceled. The web UI opens an external link through
  `POST /browser/open`.
- **Settings.** Host objects, web messages, the default script dialogs, the default context menus, the status
  bar, password autosave, autofill, pinch zoom, swipe navigation, and SmartScreen are turned off. The web UI
  talks to the host only through the HTTP API, as it does in a browser.
- **Developer tools.** DevTools and the browser accelerator keys, such as F12 and F5, are enabled only in a
  development build (`WebViewOptions.AreDevToolsEnabled`).
- **Permissions.** A request from another origin is denied. From the app origin, reading the clipboard is
  allowed, because the web UI's context menu has a Paste command, and every other permission kind that the
  WebView2 SDK defines is denied. A kind that the SDK doesn't define is left to WebView2, which prompts the
  user. A later runtime could require a new permission for something that the web UI already does. Decisions
  aren't saved in the profile.
- **Browser arguments.** `--disable-features=TcpPortRandomizationWin` turns off a Chromium feature that
  makes a small share of the connections to a loopback server fail with `net::ERR_NO_BUFFER_SPACE`, which
  the web UI sees as a failed request to the API
  ([Playwright](https://github.com/microsoft/playwright/pull/43605) turns it off for the same reason). The
  proxy can add an argument, as described below. Microsoft advises against browser arguments in production
  ([Microsoft Learn](https://learn.microsoft.com/microsoft-edge/webview2/concepts/webview-features-flags)),
  so the manager passes no others.
- **Older runtimes.** An Evergreen runtime can be older than the SDK, for example when an administrator has
  paused its updates. Two APIs that the application can work without are therefore called through
  `WebViewManager.InvokeIfSupported`, which ignores the failure that such a runtime reports:
  `CoreWebView2Settings.IsReputationCheckingRequired` and
  `CoreWebView2PermissionRequestedEventArgs.SavesInProfile`
  ([Microsoft Learn](https://learn.microsoft.com/microsoft-edge/webview2/concepts/versioning#feature-detecting-to-test-whether-the-installed-runtime-supports-recently-added-apis)).
- **Logging.** The manager creates the control outside a request, so it starts an activity of its own, and
  its log records have a trace ID ([logging](logging.md#trace-ids)).

### Proxy

The only server outside the computer that the web UI calls is the telemetry ingestion endpoint
([telemetry](telemetry.md#web-ui)). `WebViewProxy` makes WebView2 reach it through the same proxy as the host
([network and proxy](network-and-proxy.md#proxy)):

| Application proxy | Browser argument |
| --- | --- |
| The system proxy | None. WebView2 follows the Windows proxy settings by itself |
| No proxy | `--no-proxy-server` |
| A proxy server that the user configured | `--proxy-server=<scheme>://<host>:<port>`, or `--no-proxy-server` if the bypass settings exclude the telemetry endpoint |

WebView2 gets no bypass list. Chromium never sends a request to a loopback address through a proxy, so the
calls to the API need no rule
([Chromium](https://chromium.googlesource.com/chromium/src/+/HEAD/net/docs/proxy.md#Implicit-bypass-rules)),
and Chromium bypass rules aren't regular expressions, which the bypass entries in the user settings are.

Chromium authenticates to a proxy server as the current Windows user for Negotiate and NTLM by itself. For
any other challenge WebView2 raises `BasicAuthenticationRequested`. The manager responds with the proxy
credentials that the user stored, and only if the server that requests them is the proxy server for the
telemetry endpoint. It cancels every other request, because WebView2 would otherwise show its own credential
dialog, and it logs a warning with the host name.

WebView2 keeps the credentials that a proxy server accepted, so it raises the event again for the same
server only after the server has rejected them. The manager then cancels the request and logs a warning. It
doesn't send the same credentials twice, because repeated failures can lock the user's account. It sends the
credentials again after the user has changed them, and in a new control.

The browser arguments belong to the browser process, and a browser process that still runs with other
arguments keeps the user data folder. That happens when the user changes the proxy settings and restarts the
application before the previous browser process has exited. WebView2 then fails with
`HRESULT_FROM_WIN32(ERROR_INVALID_STATE)`, and the manager creates the environment and the control again
every 250 milliseconds for up to 5 seconds.

### Failures

| Failure | What the manager does | Exit code |
| --- | --- | --- |
| The start page, `wwwroot\index.html`, isn't in the application directory | Ends the application | `UserInterfaceMissing` (2) |
| The WebView2 Runtime isn't installed | Ends the application. The message has the link to Microsoft's installer | `WebViewRuntimeMissing` (1223) |
| The environment or the control can't be created | Ends the application. The message includes the exception | `WebViewUnavailable` (3) |
| The render process of the web UI exits | Reloads the page. If the reload fails, creates a new control | |
| The browser process exits unexpectedly | Creates a new environment and a new control | |
| A fourth process failure within five minutes of three recoveries | Ends the application | `WebViewFailed` (4) |
| A GPU or utility process exits, or the render process stops responding | Logs it. WebView2 recovers by itself | |

A reload and a new control count toward the same limit, which `WebViewRecoveryLimiter` sets to three
recoveries within five minutes. Without a limit, a web UI that fails on every load would be reloaded
forever. The WebView2 documentation sets no limit, so the values are the application's own.

To end the application, the manager raises `Failed` once. `MainForm` then shows a task dialog that says what
happened and what the user can do, closes, and returns the exit code of the failure from its message loop.
The dialog text is in English, whatever the web UI language is. The manager raises the event, and starts
every recovery, in a callback that it posts to the UI thread. WebView2 doesn't support a modal dialog or a
nested message loop inside one of its event handlers.

Only an exception from WebView2 is a WebView2 failure. The manager reads what the application itself provides,
such as the API address, before its first WebView2 call, and an exception from that code is a defect that
ends the process like any other unhandled exception. A recovery from a browser process exit replaces a
control that is still being created, and what that control was doing no longer ends the application.

Every failure is logged. An exception that ends the application is also sent as
[telemetry](telemetry.md), except for a missing runtime, which the message already explains to the user.

Closing the form while WebView2 is still initializing aborts the initialization. That isn't a failure, and
the exit code is 0.

### File picker

`POST /files/choose` lets the user choose an existing file of a type and returns its path. Nothing opens the
file. The route exists because a route never opens a dialog as a side effect
([HTTP API](http-api.md#rules)). The web UI passes the path of a Power BI Desktop file to
`POST /power-bi/desktop/reports/open` ([Power BI Desktop](power-bi-desktop.md#opening-a-file)).

`FilePicker` shows the Windows Open dialog with the main form as its owner, so the form can't be used while
the dialog is open. It shows the dialog on an STA thread of its own, with the window handle from
`MainFormDispatcher`. The dialog blocks its thread until the user closes it, and the UI thread has to keep
processing messages so that the main form can still close, for example when an installer asks the application
to exit. The Windows App SDK file picker also shows its dialog on a background thread, with the window as
the owner
([source](https://github.com/microsoft/WindowsAppSDK/blob/main/dev/Interop/StoragePickers/FileOpenPicker.cpp)).

- Only one dialog is open at a time. A request that arrives while the dialog is open gets that dialog's
  result.
- The dialog can't be closed from code, so aborting the request doesn't close it.
- The dialog opens in the folder that Windows remembers for the application. The picker sets no initial
  directory, which would override that folder
  ([Microsoft Learn](https://learn.microsoft.com/windows/win32/api/shobjidl_core/nf-shobjidl_core-ifiledialog-setfolder)).
- The response has no `path` member if the user cancels the dialog or the application has no main form.

### Browser launcher

`POST /browser/open` opens a page in the user's default browser. The address must be an `https` or `http`
URL on one of the sites in `TrustedSites`, or on a subdomain of one: the application's own site, its
documentation and releases, and the sites that its features link to. A link can come from the text in a model
or in a file that the web UI displays, so any other URL is a validation error.

`DefaultBrowserLauncher` starts the URL through the Windows shell (`UseShellExecute`), which opens whatever
its argument specifies, including a program. It therefore checks the URL again, whatever its caller has
checked, and passes the canonical form of the URL. The link in the message for a missing WebView2 Runtime goes
through the same launcher. If Windows can't open the URL, for example because no program is associated with
the URL scheme, the launcher throws `Win32Exception`. The message then stays open and nothing else happens,
and the route responds with status 500 and the code `Unexpected` ([HTTP API](http-api.md)).

The sign-in to the [Power BI service](power-bi-service.md) opens its page in the system browser with
`OpenSignInPage`, which no route calls. The page must be an `https` URL on the host of the authority that
signs the account in, or on the sign-in host of a Microsoft cloud (`EntraSignInSites`). These sites aren't in
`TrustedSites`, so a link in the web UI can never open a sign-in or consent page.

## Rules

- Don't add a `FormClosing` handler that cancels the close or waits, and don't show a dialog that the user
  must answer before the form can close.
- Don't call WebView2 from a thread other than the UI thread, and don't show a dialog or start a recovery
  inside a WebView2 event handler. Post the work to the UI thread.
- Never change `WebViewManager.AppOrigin`. The data that the web UI keeps in `localStorage` belongs to that
  origin.
- Never change the name of `window.bravoHost` or of its members without changing the web UI and its
  development server in the same commit.
- Don't put the API token anywhere but in `window.bravoHost`, and define the object only in the app origin.
- Turn on a WebView2 setting only when the web UI needs it, and update
  `Start_Settings_DisableWhatTheWebUIDoesNotUse` with it.
- When a WebView2 SDK update defines a new permission kind, decide its state in
  `WebViewManager.GetPermissionState`. `GetPermissionState_EveryKindThatTheSdkDefines_HasAState` fails until
  then.
- Don't add a browser argument unless the application can't work without it, and say why in a comment.
- Don't pass WebView2 a bypass list, a proxy user name, or a password.
- Call a WebView2 API that an older runtime lacks through `InvokeIfSupported` if the application can work
  without it. Don't use it for an API that the application needs.
- Never change an exit code, the registry value that hides the version, or its meaning.
- Show a dialog that waits for the user on a thread of its own, with the window handle from
  `MainFormDispatcher`, and allow only one at a time.
- Don't start a process with `UseShellExecute` for a string that wasn't checked against `TrustedSites`, or
  against `EntraSignInSites` for a sign-in page.
- Add a site to `TrustedSites` only if the application itself links to it.
- Keep the background colors in `MainForm` equal to those in `web/css/colors.less`.
  `GetBackColor_AnyColorScheme_IsTheWebUIBackgroundColor` fails otherwise.

## Tests

`WebViewManagerTests` runs the manager with the real WebView2 Runtime, in a window that is positioned off the
screen, with a test page in place of the web UI and the API that the application builds. The page reports
through the document title, because web messages are disabled. Each test has its own user data folder in a
temporary directory and waits for the browser process to exit before it deletes the folder.

- A test simulates a process failure by ending the render process, the GPU process, or the browser process of
  its own WebView2. It doesn't crash the process, because a crash makes WebView2 write a minidump that Windows
  can send to Microsoft
  ([Microsoft Learn](https://learn.microsoft.com/microsoft-edge/webview2/concepts/data-privacy#custom-crash-reporting)).
- The proxy tests use `TestProxy` on the loopback address and a telemetry host name that no server has.
- `WebViewManagerAppOriginTests`, `WebViewManagerConnectionScriptTests`, `WebViewManagerPermissionTests`,
  `WebViewManagerRuntimeTests`, `WebViewProxyTests`, and `WebViewRecoveryLimiterTests` need no WebView2
  Runtime.

`MainFormTests` covers the title, the exit codes, the messages, the theme, and the background colors, and it
runs the real form with the application's services for the cases that need a window. `MainFormOptionsTests`
reads the registry value from a key that `TemporaryRegistryKey` creates. No test reads the key of the installed
application or writes a Windows setting.

`BravoProcessTests` starts the real `Bravo.exe`. It sends the two end-session messages as Restart Manager
does, both to the running application after WebView2 has been created, and while the message for a WebView2
failure is shown. To make the application fail, the test passes an empty directory in
`--dev-browser-executable-folder`, so WebView2 finds no runtime. The `WEBVIEW2_BROWSER_EXECUTABLE_FOLDER`
environment variable isn't used for this, because WebView2 ignores the `WEBVIEW2_*` variables in an elevated
process, and the tests run elevated on a CI runner. The tests find the message as the visible window that the
main form owns.

`FilePickerTests` passes a function in place of the dialog, and `DefaultBrowserLauncherTests` covers only the
URLs that the launcher rejects. No test shows the Windows Open dialog or opens a browser, so check both by
hand when you change them. The title bar colors are also checked by hand, because a test doesn't see what
Windows draws. `TestApi` registers substitutes for `IFilePicker` and `IBrowserLauncher`.
