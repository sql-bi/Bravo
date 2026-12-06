using System;
using System.Diagnostics;
using System.Drawing;
using System.IO;
using System.Net;
using System.Runtime.InteropServices;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Threading.Tasks;
using System.Windows.Forms;
using Bravo.Api.Security;
using Bravo.Api.Server;
using Bravo.Core.Network;
using Bravo.Core.Settings;
using Bravo.Core.Telemetry;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using Microsoft.Web.WebView2.Core;
using Microsoft.Web.WebView2.WinForms;

namespace Bravo.Desktop.WebView;

/// <summary>
/// Manages the WebView2 control that shows the web UI in the main form. It creates the control, serves the web
/// UI under <see cref="AppOrigin"/>, gives the web UI the API address and token, cancels every navigation to
/// another origin, and recovers from WebView2 process failures.
/// </summary>
/// <remarks>
/// Call the instance members on the UI thread.
/// </remarks>
internal sealed partial class WebViewManager : IDisposable
{
    /// <summary>
    /// The virtual host name that WebView2 maps to the web UI directory.
    /// </summary>
    internal const string AppHostName = "bravo.invalid";

    // WebView2 serves the web UI itself, under a virtual host name. This gives the web UI the same origin on
    // every run, so the data it keeps in localStorage survives a restart. The API can't serve it, because
    // Windows assigns the API port when the host starts. The .invalid top-level domain is reserved, so the name
    // can't collide with a real site, and WebView2 resolves it without a DNS lookup.
    // https://www.rfc-editor.org/rfc/rfc6761.html#section-6.4
    // https://learn.microsoft.com/dotnet/api/microsoft.web.webview2.core.corewebview2.setvirtualhostnametofoldermapping
    /// <summary>
    /// The web UI origin in WebView2.
    /// </summary>
    internal const string AppOrigin = "https://" + AppHostName;

    // The web UI reads the connection from window.bravoHost, and so does the development server when the web
    // UI runs in a browser. Never rename the object or its members.
    private const string ConnectionObjectName = "bravoHost";

    private const string ActivityName = "Bravo.WebView2";

    // HRESULT_FROM_WIN32(ERROR_INVALID_STATE). WebView2 can't create a control while a browser process that was
    // started with other environment options, such as other browser arguments, uses the user data folder.
    // https://learn.microsoft.com/microsoft-edge/webview2/concepts/user-data-folder
    private const int UserDataFolderInUse = unchecked((int)0x8007139F);

    // Turns off the Chromium feature TcpPortRandomizationWin, which is on by default since Chromium 141 on
    // Windows 11 version 22H2 and later. With the feature, Windows assigns a random client port to each TCP
    // connection, and a small share of the connections to a server on the loopback address, such as the API,
    // fail immediately with WSAENOBUFS. Chromium reports net::ERR_NO_BUFFER_SPACE and doesn't retry, so a
    // request from the web UI fails with "Failed to fetch". Playwright turns the feature off for the same reason
    // (https://github.com/microsoft/playwright/pull/43605).
    //
    // Microsoft advises against browser arguments in production, because a later WebView2 Runtime can change or
    // remove them. This one is used anyway. WebView2 merges the application's --disable-features list with the
    // lists in the WEBVIEW2_ADDITIONAL_BROWSER_ARGUMENTS environment variable and in the
    // AdditionalBrowserArguments policy.
    // https://learn.microsoft.com/microsoft-edge/webview2/concepts/webview-features-flags
    //
    // Remove the argument when the WebView2 Runtime has a fix for https://issues.chromium.org/issues/572515601.
    private const string DisableTcpPortRandomization = "--disable-features=TcpPortRandomizationWin";

    // The time to keep retrying while the browser process of a previous run exits and releases the user data
    // folder.
    private static readonly TimeSpan s_userDataFolderTimeout = TimeSpan.FromSeconds(5);
    private static readonly TimeSpan s_userDataFolderRetryDelay = TimeSpan.FromMilliseconds(250);

    private readonly WebViewOptions _options;
    private readonly IApiAddressProvider _apiAddress;
    private readonly ApiToken _apiToken;
    private readonly WebViewProxy _proxy;
    private readonly WebViewRecoveryLimiter _recoveryLimiter;
    private readonly TimeProvider _timeProvider;
    private readonly ITelemetryClient _telemetry;
    private readonly ILogger<WebViewManager> _logger;

    private Control? _parent;
    private Theme _theme = Theme.Auto;
    private Color _backgroundColor = Color.White;
    private CoreWebView2Environment? _environment;
    private WebView2? _webView;

    // The number of the last call to CreateWebViewAsync. A call whose number is lower has been replaced.
    private int _creation;

    // A hash of the proxy server and the credentials that the current control last sent to it.
    private string? _sentCredentials;
    private bool _hasFailed;
    private bool _isDisposed;

    public WebViewManager(
        IOptions<WebViewOptions> options,
        IApiAddressProvider apiAddress,
        ApiToken apiToken,
        WebViewProxy proxy,
        WebViewRecoveryLimiter recoveryLimiter,
        TimeProvider timeProvider,
        ITelemetryClient telemetry,
        ILogger<WebViewManager> logger)
    {
        _options = options.Value;
        _apiAddress = apiAddress;
        _apiToken = apiToken;
        _proxy = proxy;
        _recoveryLimiter = recoveryLimiter;
        _timeProvider = timeProvider;
        _telemetry = telemetry;
        _logger = logger;
    }

    /// <summary>
    /// Occurs each time a navigation completes, whether it succeeded or not. That's after the web UI first
    /// loads, and after each reload or new control that follows a process failure.
    /// </summary>
    public event EventHandler? NavigationCompleted;

    /// <summary>
    /// Occurs at most once, when WebView2 can't show the web UI and the manager can't recover. The handler runs
    /// on the UI thread, outside any WebView2 event handler, so it can show a dialog.
    /// </summary>
    public event EventHandler<WebViewFailedEventArgs>? Failed;

    /// <summary>
    /// Gets the <see cref="Microsoft.Web.WebView2.Core.CoreWebView2"/> of the current control, or
    /// <see langword="null"/> if no control is initialized.
    /// </summary>
    internal CoreWebView2? CoreWebView2 => _webView?.CoreWebView2;

    /// <summary>
    /// Gets the WebView2 environment of the current control, or <see langword="null"/> if no control exists.
    /// It's available before the control is initialized.
    /// </summary>
    internal CoreWebView2Environment? Environment => _environment;

    /// <summary>
    /// Creates the WebView2 control as a child of the specified control, whose handle must exist, and navigates
    /// to the web UI. The control stays hidden until the first navigation completes.
    /// </summary>
    public void Start(Control parent)
    {
        ObjectDisposedException.ThrowIf(_isDisposed, this);

        _parent = parent;
        Observe(CreateWebViewAsync());
    }

    /// <summary>
    /// Sets the color scheme that the web UI reads as <c>prefers-color-scheme</c> and the background color of
    /// the control. If the control doesn't exist yet, the values are applied when it's created.
    /// </summary>
    public void SetTheme(Theme theme, Color backgroundColor)
    {
        _theme = theme;
        _backgroundColor = backgroundColor;
        if (_webView is not { } webView)
        {
            return;
        }

        try
        {
            webView.DefaultBackgroundColor = backgroundColor;
            if (webView.CoreWebView2 is { } coreWebView)
            {
                coreWebView.Profile.PreferredColorScheme = ToColorScheme(theme);
            }
        }
        catch (Exception exception) when (IsWebView2Exception(exception))
        {
            // A process failure left this control unusable. The control that replaces it gets the theme when
            // it's created.
        }
    }

    public void Dispose()
    {
        if (_isDisposed)
        {
            return;
        }

        _isDisposed = true;
        DisposeWebView();
    }

    /// <summary>
    /// Determines whether the specified URL is an absolute URL in <see cref="AppOrigin"/>.
    /// </summary>
    internal static bool IsAppOrigin(string? url)
    {
        return Uri.TryCreate(url, UriKind.Absolute, out var uri)
            && uri.Scheme == Uri.UriSchemeHttps
            && uri.IsDefaultPort
            && string.Equals(uri.IdnHost, AppHostName, StringComparison.OrdinalIgnoreCase);
    }

    /// <summary>
    /// Creates the script that gives the web UI the API base URL and the API token, as the
    /// <c>window.bravoHost</c> object with the <c>address</c> and <c>token</c> members.
    /// </summary>
    /// <remarks>
    /// WebView2 runs the script in every document, including the documents in frames, before any script of the
    /// document. The script defines the object only in a document in <see cref="AppOrigin"/>, so a document
    /// from another origin never gets the token. The object is frozen and the property is neither writable nor
    /// configurable, so no script can replace or change the connection.
    /// </remarks>
    internal static string CreateConnectionScript(Uri apiAddress, string token)
    {
        ArgumentNullException.ThrowIfNull(apiAddress);
        ArgumentException.ThrowIfNullOrEmpty(token);

        // JsonSerializer writes each value as a JSON string, which is also a JavaScript string literal. The
        // address has no trailing slash, because the web UI appends route paths that start with a slash.
        var origin = JsonSerializer.Serialize(AppOrigin);
        var name = JsonSerializer.Serialize(ConnectionObjectName);
        var address = JsonSerializer.Serialize(apiAddress.GetLeftPart(UriPartial.Authority));
        var tokenValue = JsonSerializer.Serialize(token);

        return $$"""
            (() => {
                if (window.location.origin !== {{origin}}) {
                    return;
                }
                Object.defineProperty(window, {{name}}, {
                    value: Object.freeze({ address: {{address}}, token: {{tokenValue}} }),
                    writable: false,
                    configurable: false,
                    enumerable: false
                });
            })();
            """;
    }

    // The method lists every CoreWebView2PermissionKind that it decides, so that an update of the WebView2 SDK
    // can't change a decision. When an update adds a kind, a test fails until the kind is added here.
    /// <summary>
    /// Returns the state for a permission request of the specified kind from the document at the specified
    /// URL.
    /// </summary>
    /// <returns>
    /// The state, or <see langword="null"/> to leave the request to WebView2, which normally prompts the user.
    /// </returns>
    internal static CoreWebView2PermissionState? GetPermissionState(CoreWebView2PermissionKind kind, string? url)
    {
        if (!IsAppOrigin(url))
        {
            return CoreWebView2PermissionState.Deny;
        }

        return kind switch
        {
            // The context menu of the web UI reads the clipboard for its Paste command.
            CoreWebView2PermissionKind.ClipboardRead => CoreWebView2PermissionState.Allow,

            // The kinds that the web UI doesn't use.
            CoreWebView2PermissionKind.UnknownPermission
                or CoreWebView2PermissionKind.Microphone
                or CoreWebView2PermissionKind.Camera
                or CoreWebView2PermissionKind.Geolocation
                or CoreWebView2PermissionKind.Notifications
                or CoreWebView2PermissionKind.OtherSensors
                or CoreWebView2PermissionKind.MultipleAutomaticDownloads
                or CoreWebView2PermissionKind.FileReadWrite
                or CoreWebView2PermissionKind.Autoplay
                or CoreWebView2PermissionKind.LocalFonts
                or CoreWebView2PermissionKind.MidiSystemExclusiveMessages
                or CoreWebView2PermissionKind.WindowManagement
                or CoreWebView2PermissionKind.PersistentStorage => CoreWebView2PermissionState.Deny,

            // A kind that a later WebView2 Runtime added. Don't deny it. A later runtime could require a new
            // permission for something that the web UI already does, and a denial would then break the web UI
            // with no way for the user to allow it.
            _ => null,
        };
    }

    /// <summary>
    /// Invokes the specified action, which calls a WebView2 API that the application can work without, and
    /// ignores the failure that an older WebView2 Runtime reports for an API that it doesn't have.
    /// </summary>
    /// <remarks>
    /// An Evergreen runtime can be older than the SDK, for example when an administrator has paused its
    /// updates.
    /// https://learn.microsoft.com/microsoft-edge/webview2/concepts/versioning#feature-detecting-to-test-whether-the-installed-runtime-supports-recently-added-apis
    /// </remarks>
    internal static void InvokeIfSupported(Action action)
    {
        try
        {
            action();
        }
        catch (Exception exception) when (IsNotSupportedByRuntime(exception))
        {
        }
    }

    // The runtime reports an interface that it lacks with E_NOINTERFACE. The SDK then throws an
    // InvalidCastException, whose HRESULT is always that value, or a NotImplementedException that wraps one.
    private static bool IsNotSupportedByRuntime(Exception exception)
    {
        return exception is InvalidCastException or NotImplementedException { InnerException: InvalidCastException };
    }

    // Returns whether the exception has one of the types that the WebView2 SDK throws for its own failures: a
    // COM error, a user data folder that can't be accessed, a runtime that lacks an interface, or a control
    // that is unusable because the browser process exited.
    private static bool IsWebView2Exception(Exception exception)
    {
        return exception is COMException
            or UnauthorizedAccessException
            or IOException
            or InvalidOperationException
            or ArgumentException
            or NotImplementedException
            or InvalidCastException;
    }

    private static CoreWebView2PreferredColorScheme ToColorScheme(Theme theme)
    {
        return theme switch
        {
            Theme.Auto => CoreWebView2PreferredColorScheme.Auto,
            Theme.Light => CoreWebView2PreferredColorScheme.Light,
            Theme.Dark => CoreWebView2PreferredColorScheme.Dark,
            _ => throw new ArgumentOutOfRangeException(nameof(theme), theme, "The theme is not supported."),
        };
    }

    // Returns a hash that identifies the credentials and the server that they're for. The manager keeps the
    // hash to recognize the credentials, so that it doesn't keep the password.
    private static string HashCredentials(Uri server, NetworkCredential credential)
    {
        var text = string.Join('\n', server.Authority, credential.Domain, credential.UserName, credential.Password);

        return Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(text)));
    }

    // Awaits a task that no caller awaits. The task handles the WebView2 failures itself, so an exception that
    // it throws is a defect. This method is async void, so the exception propagates out of the message loop and
    // the process terminates as it does for any other unhandled exception.
    private static async void Observe(Task task)
    {
        await task.ConfigureAwait(true);
    }

    private async Task CreateWebViewAsync()
    {
        // This method runs outside a request, at startup and each time the control is created again. Start an
        // activity so that its log records have a trace ID.
        using var activity = new Activity(ActivityName).Start();

        if (!File.Exists(_options.HostPage))
        {
            Fail(WebViewFailure.HostPageNotFound, exception: null);
            return;
        }

        // Read what the application itself provides before the first WebView2 call. An exception from this
        // code is a defect, and the catch clauses below must not take it for a WebView2 failure.
        var script = CreateConnectionScript(_apiAddress.GetAddress(), _apiToken.Value);
        var contentDirectory = Path.GetDirectoryName(_options.HostPage);
        var hostPageUrl = $"{AppOrigin}/{Path.GetFileName(_options.HostPage)}";
        var browserArguments = GetBrowserArguments();

        var creation = ++_creation;
        try
        {
            await InitializeWebViewAsync(creation, script, contentDirectory, hostPageUrl, browserArguments).ConfigureAwait(true);
        }
        catch (WebView2RuntimeNotFoundException exception)
        {
            Fail(WebViewFailure.RuntimeNotFound, exception);
        }
        catch (Exception exception) when (IsWebView2Exception(exception))
        {
            // A creation that has been replaced fails because a recovery from a browser process failure has
            // disposed its control. Only a failure of the current creation ends the application.
            if (creation == _creation)
            {
                Fail(WebViewFailure.InitializationFailed, exception);
            }
        }
    }

    private async Task InitializeWebViewAsync(
        int creation, string script, string? contentDirectory, string hostPageUrl, string browserArguments)
    {
        if (await CreateCoreWebView2Async(creation, browserArguments).ConfigureAwait(true) is not { } coreWebView)
        {
            return;
        }

        ApplySettings(coreWebView.Settings);

        // Set the color scheme before the navigation. The web UI reads prefers-color-scheme as soon as its
        // first script runs.
        coreWebView.Profile.PreferredColorScheme = ToColorScheme(_theme);
        coreWebView.NavigationStarting += OnNavigationStarting;
        coreWebView.FrameNavigationStarting += OnFrameNavigationStarting;
        coreWebView.NewWindowRequested += OnNewWindowRequested;
        coreWebView.PermissionRequested += OnPermissionRequested;
        coreWebView.DownloadStarting += OnDownloadStarting;
        coreWebView.BasicAuthenticationRequested += OnBasicAuthenticationRequested;
        coreWebView.NavigationCompleted += OnNavigationCompleted;
        coreWebView.ProcessFailed += OnProcessFailed;

        // Await the registration before navigating. Only a completed registration is certain to run the script
        // in the next document.
        // https://learn.microsoft.com/dotnet/api/microsoft.web.webview2.core.corewebview2.addscripttoexecuteondocumentcreatedasync
        _ = await coreWebView.AddScriptToExecuteOnDocumentCreatedAsync(script).ConfigureAwait(true);
        if (!IsCurrent(creation))
        {
            return;
        }

        // Deny cross-origin access, so that a document from another origin can't load the web UI files, not
        // even as a script or image source.
        coreWebView.SetVirtualHostNameToFolderMapping(AppHostName, contentDirectory, CoreWebView2HostResourceAccessKind.Deny);
        coreWebView.Navigate(hostPageUrl);
    }

    // Returns whether the creation with the specified number is still in progress, which it isn't after the
    // manager was disposed or a recovery from a browser process failure replaced it.
    private bool IsCurrent(int creation)
    {
        return !_isDisposed && creation == _creation;
    }

    // Returns the CoreWebView2 of a new control, or null if the creation is no longer the current one.
    private async Task<CoreWebView2?> CreateCoreWebView2Async(int creation, string browserArguments)
    {
        var environmentOptions = new CoreWebView2EnvironmentOptions { AdditionalBrowserArguments = browserArguments };
        var startTimestamp = _timeProvider.GetTimestamp();
        while (true)
        {
            try
            {
                var environment = await CoreWebView2Environment
                    .CreateAsync(_options.BrowserExecutableFolder, _options.UserDataFolder, environmentOptions)
                    .ConfigureAwait(true);
                if (!IsCurrent(creation))
                {
                    return null;
                }

                // WebView2 raises BrowserProcessExited after the browser process has exited and released the
                // user data folder. The handler captures the environment, so that it can ignore the event of
                // an environment that has been replaced.
                _environment = environment;
                environment.BrowserProcessExited += (_, e) => OnBrowserProcessExited(environment, e);

                // Keep the control hidden until the first navigation completes. DefaultBackgroundColor alone
                // can leave a white flicker before it takes effect.
                // https://learn.microsoft.com/dotnet/api/microsoft.web.webview2.core.corewebview2controller.defaultbackgroundcolor
                var webView = new WebView2 { Dock = DockStyle.Fill, Visible = false, DefaultBackgroundColor = _backgroundColor };
                _webView = webView;
                _parent!.Controls.Add(webView);
                await webView.EnsureCoreWebView2Async(environment).ConfigureAwait(true);
                if (!IsCurrent(creation))
                {
                    return null;
                }

                Log.Created(_logger, environment.BrowserVersionString);

                return webView.CoreWebView2;
            }
            catch (COMException exception) when (exception.HResult == UserDataFolderInUse
                && IsCurrent(creation)
                && _timeProvider.GetElapsedTime(startTimestamp) < s_userDataFolderTimeout)
            {
                // The browser process of the previous run is still exiting, and that run had other browser
                // arguments, for example because the user changed the proxy settings and restarted the
                // application. Microsoft's guidance is not to retry after this error. The retry is deliberate.
                // The conflict ends when that process exits, so create the environment and the control again
                // until the timeout elapses.
                // https://learn.microsoft.com/microsoft-edge/webview2/reference/win32/icorewebview2environment
                Log.UserDataFolderInUse(_logger);
                DisposeWebView();
                await Task.Delay(s_userDataFolderRetryDelay, _timeProvider).ConfigureAwait(true);
                if (!IsCurrent(creation))
                {
                    return null;
                }
            }
        }
    }

    private string GetBrowserArguments()
    {
        return _proxy.AdditionalBrowserArguments is { } proxyArguments
            ? $"{DisableTcpPortRandomization} {proxyArguments}"
            : DisableTcpPortRandomization;
    }

    // Turns off every WebView2 feature that the web UI doesn't use. Turn a setting on only when the web UI
    // needs it, and update WebViewManagerTests.Start_Settings_DisableWhatTheWebUIDoesNotUse with it.
    private void ApplySettings(CoreWebView2Settings settings)
    {
        // The web UI communicates with the host only through the HTTP API, as it does in a browser, which has
        // neither host objects nor web messages.
        settings.AreHostObjectsAllowed = false;
        settings.IsWebMessageEnabled = false;
        settings.AreDefaultScriptDialogsEnabled = false;
        settings.AreDefaultContextMenusEnabled = false;
        settings.IsStatusBarEnabled = false;
        settings.IsPasswordAutosaveEnabled = false;
        settings.IsGeneralAutofillEnabled = false;
        settings.IsPinchZoomEnabled = false;
        settings.IsSwipeNavigationEnabled = false;

        // Microsoft Defender SmartScreen has no URL to check, because navigation never leaves the app origin
        // and every download is canceled. A runtime that is too old for the setting keeps its default.
        InvokeIfSupported(() => settings.IsReputationCheckingRequired = false);

        // The browser accelerator keys include F12, F5, and Ctrl+F. The keys for editing and moving in text,
        // such as Ctrl+C and Ctrl+V, work in every build.
        settings.AreDevToolsEnabled = _options.AreDevToolsEnabled;
        settings.AreBrowserAcceleratorKeysEnabled = _options.AreDevToolsEnabled;
    }

    private void OnNavigationStarting(object? sender, CoreWebView2NavigationStartingEventArgs e)
    {
        // Top-level navigation stays in the app origin. The web UI opens an external link in the default
        // browser through the API.
        e.Cancel = !IsAppOrigin(e.Uri);
    }

    private void OnFrameNavigationStarting(object? sender, CoreWebView2NavigationStartingEventArgs e)
    {
        // A frame can also load an about: URL, such as about:blank or about:srcdoc. No server provides such a
        // document. Its content comes from the document that created the frame.
        var isAbout = e.Uri.StartsWith("about:", StringComparison.OrdinalIgnoreCase);
        e.Cancel = !isAbout && !IsAppOrigin(e.Uri);
    }

    private void OnNewWindowRequested(object? sender, CoreWebView2NewWindowRequestedEventArgs e)
    {
        // The request is handled and gets no window, so WebView2 opens none.
        e.Handled = true;
    }

    private void OnPermissionRequested(object? sender, CoreWebView2PermissionRequestedEventArgs e)
    {
        if (GetPermissionState(e.PermissionKind, e.Uri) is not { } state)
        {
            // The state stays Default, and WebView2 does what it does by default, which is normally to prompt
            // the user.
            return;
        }

        e.State = state;

        // Don't save the decision in the profile, so that a later application version can decide
        // differently. A runtime that is too old for the property saves it.
        InvokeIfSupported(() => e.SavesInProfile = false);
    }

    private void OnDownloadStarting(object? sender, CoreWebView2DownloadStartingEventArgs e)
    {
        e.Cancel = true;
        e.Handled = true;
    }

    // WebView2 raises this event when a server or a proxy server requests authentication that WebView2 doesn't
    // handle by itself. Only the proxy server for the remote server of the web UI gets credentials, and only
    // the ones that the user stored, and only once. Every other request is canceled.
    private async void OnBasicAuthenticationRequested(object? sender, CoreWebView2BasicAuthenticationRequestedEventArgs e)
    {
        // Don't dispose the deferral in a using statement. Complete is called below, and disposing a completed
        // deferral throws.
        var deferral = e.GetDeferral();

        // WebViewProxy.GetCredential must not run on a UI thread. An exception that it throws is a defect, so
        // it isn't caught here.
        var credential = Uri.TryCreate(e.Uri, UriKind.Absolute, out var server)
            ? await Task.Run(() => _proxy.GetCredential(server)).ConfigureAwait(true)
            : null;
        try
        {
            RespondToAuthentication(e, server, credential);
            deferral.Complete();
        }
        catch (Exception exception) when (IsWebView2Exception(exception))
        {
            // The control was closed while the credentials were read, so nothing waits for the response.
        }
    }

    private void RespondToAuthentication(
        CoreWebView2BasicAuthenticationRequestedEventArgs e, Uri? server, NetworkCredential? credential)
    {
        if (server is null || credential is null)
        {
            // If a request is neither canceled nor given credentials, WebView2 shows its own dialog and
            // prompts the user for a password.
            // https://learn.microsoft.com/dotnet/api/microsoft.web.webview2.core.corewebview2.basicauthenticationrequested
            e.Cancel = true;
            Log.CredentialsNotSent(_logger, server?.Host ?? "(invalid URL)");
            return;
        }

        // WebView2 keeps the credentials that a server accepted and sends them by itself, so it requests the
        // same server's credentials again only after the server has rejected them. Sending them again would
        // fail again, and repeated failures can lock the user's account. Changed credentials are sent once.
        var credentials = HashCredentials(server, credential);
        if (credentials == _sentCredentials)
        {
            e.Cancel = true;
            Log.CredentialsRejected(_logger, server.Host);
            return;
        }

        _sentCredentials = credentials;
        e.Response.UserName = CredentialUserName.FromCredential(credential);
        e.Response.Password = credential.Password;
    }

    private void OnNavigationCompleted(object? sender, CoreWebView2NavigationCompletedEventArgs e)
    {
        // The control is created hidden. Show it when the first navigation completes.
        if (_webView is { Visible: false } webView)
        {
            webView.Visible = true;

            // Windows Forms gives the focus to a control when its form is activated, and the control was hidden
            // then. Select it, so that the web UI gets the keyboard focus now if the form is active, and
            // otherwise when the form is activated.
            webView.Select();
        }

        NavigationCompleted?.Invoke(this, EventArgs.Empty);
    }

    private void OnProcessFailed(object? sender, CoreWebView2ProcessFailedEventArgs e)
    {
        // A render process exit or a browser process exit loses the web UI state, so it's
        // logged as a warning. The other kinds are logged as information.
        var kind = e.ProcessFailedKind;
        var losesState = kind is CoreWebView2ProcessFailedKind.RenderProcessExited
            or CoreWebView2ProcessFailedKind.BrowserProcessExited;
        Log.ProcessFailed(
            _logger, losesState ? LogLevel.Warning : LogLevel.Information, kind, e.Reason, e.ExitCode, e.ProcessDescription);

        // Only the render process exit is handled here. The browser process exit is handled in
        // OnBrowserProcessExited, which WebView2 raises after the process has released the user data folder.
        // WebView2 restarts a GPU or a utility process by itself, an unresponsive render process isn't fatal,
        // and the web UI has no frame whose render process could exit on its own.
        // https://learn.microsoft.com/microsoft-edge/webview2/concepts/process-related-events
        if (kind == CoreWebView2ProcessFailedKind.RenderProcessExited)
        {
            Recover(WebViewFailure.RenderProcessExited, ReloadPage);
        }
    }

    private void OnBrowserProcessExited(CoreWebView2Environment environment, CoreWebView2BrowserProcessExitedEventArgs e)
    {
        // WebView2 raises this event for every browser process exit. A normal exit follows the disposal
        // of the control, so only a failed exit is a failure.
        var hasFailed = e.BrowserProcessExitKind == CoreWebView2BrowserProcessExitKind.Failed;
        if (hasFailed && ReferenceEquals(environment, _environment))
        {
            // A control that is still being created can't complete without its browser process. Replace its
            // creation now, so that its failure doesn't end the application before the recovery runs.
            _creation++;
            Recover(WebViewFailure.BrowserProcessExited, RecreateWebView);
        }
    }

    // Starts the specified recovery from a process failure, or ends the application if the manager has already
    // recovered too many times. Reloads and new controls count toward the same limit.
    private void Recover(WebViewFailure failure, Action recovery)
    {
        if (_isDisposed || _hasFailed)
        {
            return;
        }

        if (!_recoveryLimiter.TryAcquire())
        {
            Fail(failure, exception: null);
            return;
        }

        Log.Recovering(_logger, failure);
        Post(() =>
        {
            // Skip the recovery if another failure has ended the application meanwhile.
            if (!_hasFailed)
            {
                recovery();
            }
        });
    }

    private void Fail(WebViewFailure failure, Exception? exception)
    {
        if (_isDisposed || _hasFailed)
        {
            return;
        }

        _hasFailed = true;
        Log.Failed(_logger, exception, failure);

        // A missing runtime is an anticipated failure. The message tells the user to install the runtime.
        if (exception is not null && failure != WebViewFailure.RuntimeNotFound)
        {
            _telemetry.TrackException(exception);
        }

        var e = new WebViewFailedEventArgs(failure, exception);
        Post(() => Failed?.Invoke(this, e));
    }

    // Invokes the action on the UI thread after the current WebView2 event handler has returned. WebView2
    // doesn't support a modal dialog or a nested message loop inside one of its event handlers, and the Failed
    // handler shows a dialog. A recovery is posted too, so that the control isn't reloaded or disposed while
    // one of its event handlers runs.
    // https://learn.microsoft.com/microsoft-edge/webview2/concepts/threading-model#reentrancy
    private void Post(Action action)
    {
        if (_parent is { IsHandleCreated: true, IsDisposed: false } parent)
        {
            _ = parent.BeginInvoke(() =>
            {
                if (!_isDisposed)
                {
                    action();
                }
            });
        }
    }

    private void ReloadPage()
    {
        try
        {
            _webView?.CoreWebView2?.Reload();
        }
        catch (Exception exception) when (IsWebView2Exception(exception))
        {
            // The control can't reload the page, for example because its browser process has exited too.
            // Create a new control instead.
            Log.ReloadFailed(_logger, exception);
            RecreateWebView();
        }
    }

    private void RecreateWebView()
    {
        DisposeWebView();
        Observe(CreateWebViewAsync());
    }

    private void DisposeWebView()
    {
        if (_webView is not { } webView)
        {
            return;
        }

        _webView = null;
        _environment = null;

        // The browser process of the next control has no credentials yet, so it requests them again.
        _sentCredentials = null;
        webView.Parent?.Controls.Remove(webView);

        // Disposing the control closes its CoreWebView2. The browser process then exits, because no other
        // control uses it, and BrowserProcessExited reports a normal exit.
        webView.Dispose();
    }

    private static partial class Log
    {
        // Logged at startup and each time a recovery creates the control again.
        [LoggerMessage(EventId = 1, Level = LogLevel.Information, Message = "Created the WebView2 control. WebView2 Runtime version: {Version}.")]
        public static partial void Created(ILogger logger, string version);

        [LoggerMessage(
            EventId = 2,
            Message = "A WebView2 process failed. Kind: {Kind}. Reason: {Reason}. Exit code: {ExitCode}. Process: {ProcessDescription}.")]
        public static partial void ProcessFailed(
            ILogger logger,
            LogLevel level,
            CoreWebView2ProcessFailedKind kind,
            CoreWebView2ProcessFailedReason reason,
            int exitCode,
            string processDescription);

        [LoggerMessage(EventId = 3, Level = LogLevel.Information, Message = "Recovering from the WebView2 failure {Failure}.")]
        public static partial void Recovering(ILogger logger, WebViewFailure failure);

        [LoggerMessage(
            EventId = 4,
            Level = LogLevel.Error,
            Message = "WebView2 can't show the web UI because of the failure {Failure}. The application is closing.")]
        public static partial void Failed(ILogger logger, Exception? exception, WebViewFailure failure);

        // Only the host name is logged. The URL can contain a path, a query string, or a user name.
        [LoggerMessage(
            EventId = 5,
            Level = LogLevel.Warning,
            Message = "No credentials were sent to '{Host}', which requested authentication from WebView2. Only the proxy server for the telemetry endpoint gets the stored proxy credentials.")]
        public static partial void CredentialsNotSent(ILogger logger, string host);

        [LoggerMessage(
            EventId = 6,
            Level = LogLevel.Information,
            Message = "The WebView2 user data folder is still in use by a browser process that was started with other arguments. Creating the control again.")]
        public static partial void UserDataFolderInUse(ILogger logger);

        [LoggerMessage(
            EventId = 7,
            Level = LogLevel.Warning,
            Message = "The proxy server '{Host}' rejected the stored proxy credentials, so they weren't sent again.")]
        public static partial void CredentialsRejected(ILogger logger, string host);

        [LoggerMessage(
            EventId = 8,
            Level = LogLevel.Warning,
            Message = "Failed to reload the web UI after its render process exited. Creating the control again.")]
        public static partial void ReloadFailed(ILogger logger, Exception exception);
    }
}
