using System;
using System.Diagnostics;
using System.Drawing;
using System.IO;
using System.Runtime.InteropServices;
using System.Threading.Tasks;
using System.Windows.Forms;
using Bravo.Api.Security;
using Bravo.Api.Server;
using Bravo.Core.Network;
using Bravo.Core.Settings;
using Bravo.Core.Telemetry;
using Microsoft.Extensions.Logging;
using Microsoft.Web.WebView2.Core;
using Microsoft.Web.WebView2.WinForms;

namespace Bravo.Desktop.WebView;

/// <summary>
/// Hosts the WebView2 control of the main window.
/// </summary>
/// <remarks>
/// It serves the web UI from the content folder under <see cref="PageAddress.Origin"/>, gives the web UI the base
/// URL and the token of the API, cancels every navigation to another origin, and handles a WebView2 failure as
/// <see cref="WebViewFailurePolicy"/> decides. Every member must be called on the UI thread.
/// </remarks>
internal sealed partial class WebViewHost(
    WebViewOptions options,
    IApiAddressProvider apiAddress,
    ApiToken apiToken,
    WebViewProxy proxy,
    WebViewFailurePolicy policy,
    TimeProvider timeProvider,
    IExceptionTelemetry telemetry,
    ILogger<WebViewHost> logger) : IDisposable
{
    // HRESULT_FROM_WIN32(ERROR_INVALID_STATE). WebView2 fails to create a control with this error when a browser
    // process already uses the user data folder with other environment options, here other browser arguments.
    // https://learn.microsoft.com/dotnet/api/microsoft.web.webview2.winforms.webview2.ensurecorewebview2async
    private const int DataFolderInUse = unchecked((int)0x8007139F);

    // Turns off the Chromium feature TcpPortRandomizationWin, on by default since Chromium 141 on Windows 11 22H2
    // and later, Windows Server 2025 included. With the feature, Chromium sets the socket option SO_RANDOMIZE_PORT
    // before each TCP connect(), and Windows gives the connection a random client port. About one connection in
    // 17,000 to a server on the loopback address, such as the host API, then fails at once with WSAENOBUFS, which
    // Chromium reports as net::ERR_NO_BUFFER_SPACE and does not retry: fetch() rejects with "Failed to fetch", and
    // when the request is one of those that start the web UI, the user sees the start failure page. Measured in
    // Bravo.exe with connections from the web UI to servers on the loopback address, on Windows 11 and Windows
    // Server 2025, with the WebView2 Runtime 157 and 158: 59 connections out of 1,020,000 failed with the feature,
    // 7 out of 3,060,000 without it. Playwright turns the feature off for the same reason:
    // https://github.com/microsoft/playwright/pull/43605
    //
    // Without the feature, Windows chooses the client port of each connection of WebView2 as it did before
    // Chromium 141. The only server outside the machine that the web UI calls is the telemetry ingestion endpoint,
    // over HTTPS. Microsoft advises against browser arguments in production, because a later WebView2 Runtime may
    // change or remove them (https://learn.microsoft.com/microsoft-edge/webview2/concepts/webview-features-flags);
    // this one is used anyway. WebView2 appends the arguments of the WEBVIEW2_ADDITIONAL_BROWSER_ARGUMENTS
    // environment variable and of the AdditionalBrowserArguments policy to those of the application, and merges
    // their --enable-features and --disable-features lists, where a disabled feature wins:
    // https://learn.microsoft.com/dotnet/api/microsoft.web.webview2.core.corewebview2environmentoptions.additionalbrowserarguments
    //
    // Remove the argument once the WebView2 Runtime that the application supports has a fix for
    // https://issues.chromium.org/issues/572515601. Chromium defines the feature in net/base/features.cc
    // (https://crbug.com/40744069) and sets the socket option in net/socket/tcp_socket_win.cc.
    private const string DisableTcpPortRandomization = "--disable-features=TcpPortRandomizationWin";

    /// <summary>
    /// How long <c>CreateEngineAsync</c> keeps retrying while the browser process of the previous run exits and
    /// releases the user data folder.
    /// </summary>
    private static readonly TimeSpan s_dataFolderWait = TimeSpan.FromSeconds(5);
    /// <summary>
    /// The delay between two attempts of <c>CreateEngineAsync</c>.
    /// </summary>
    private static readonly TimeSpan s_dataFolderRetryDelay = TimeSpan.FromMilliseconds(250);

    private readonly WebViewOptions _options = options;
    private readonly IApiAddressProvider _apiAddress = apiAddress;
    private readonly ApiToken _apiToken = apiToken;
    private readonly WebViewProxy _proxy = proxy;
    private readonly WebViewFailurePolicy _policy = policy;
    private readonly TimeProvider _timeProvider = timeProvider;
    private readonly IExceptionTelemetry _telemetry = telemetry;
    private readonly ILogger<WebViewHost> _logger = logger;

    private Control? _parent;
    private Theme _theme = Theme.Auto;
    private Color _backgroundColor = Color.White;
    private CoreWebView2Environment? _environment;
    private WebView2? _view;
    private bool _hasEnded;
    private bool _isDisposed;

    /// <summary>
    /// Raised each time a navigation of the control completes, whether it succeeded or not: after the first
    /// load of the web UI, and after each reload or recreation that follows a failure.
    /// </summary>
    public event EventHandler? PageLoaded;

    /// <summary>
    /// Raised at most once, when <see cref="WebViewFailurePolicy"/> decides that a failure ends the application.
    /// </summary>
    /// <remarks>
    /// The handler runs on the UI thread and outside any WebView2 event handler, so it can show a dialog.
    /// </remarks>
    public event EventHandler<WebViewEndedEventArgs>? Ended;

    /// <summary>
    /// The <see cref="CoreWebView2"/> of the current control, or <see langword="null"/> if no control is
    /// initialized.
    /// </summary>
    internal CoreWebView2? Engine => _view?.CoreWebView2;

    /// <summary>
    /// Creates the WebView2 control as a child of <paramref name="parent"/>, whose handle must exist, and
    /// navigates to the web UI.
    /// </summary>
    /// <remarks>
    /// The control stays hidden until the first navigation completes: until then the user sees the background color
    /// of <paramref name="parent"/>.
    /// </remarks>
    public void Start(Control parent)
    {
        ObjectDisposedException.ThrowIf(_isDisposed, this);

        _parent = parent;
        Observe(CreateViewAsync());
    }

    /// <summary>
    /// Sets the color scheme that the web UI reads as <c>prefers-color-scheme</c>, from
    /// <paramref name="theme"/>, and the background color of the control.
    /// </summary>
    /// <remarks>
    /// If the control does not exist yet, both values are stored and applied when it is created; otherwise they
    /// apply at once.
    /// </remarks>
    public void ApplyTheme(Theme theme, Color backgroundColor)
    {
        _theme = theme;
        _backgroundColor = backgroundColor;
        if (_isDisposed || _view is not { } view)
        {
            return;
        }

        try
        {
            view.DefaultBackgroundColor = backgroundColor;
            if (view.CoreWebView2 is { } engine)
            {
                engine.Profile.PreferredColorScheme = ToColorScheme(theme);
            }
        }
        catch (Exception exception) when (IsEngineFailure(exception))
        {
            // A failure left this control unusable. The control that replaces it gets the stored theme when it is
            // created.
        }
    }

    public void Dispose()
    {
        if (_isDisposed)
        {
            return;
        }

        _isDisposed = true;
        DisposeView();
    }

    /// <summary>
    /// Awaits a task that no caller awaits.
    /// </summary>
    /// <remarks>
    /// A WebView2 failure becomes a decision of <see cref="WebViewFailurePolicy"/>. Any other exception is a defect:
    /// this <c>async void</c> method rethrows it on the UI thread, where it is unhandled and ends the process like
    /// every other unhandled exception.
    /// </remarks>
    private async void Observe(Task step)
    {
        try
        {
            await step.ConfigureAwait(true);
        }
        catch (WebView2RuntimeNotFoundException exception)
        {
            Handle(WebViewFailure.RuntimeMissing, exception);
        }
        catch (Exception exception) when (IsEngineFailure(exception))
        {
            Handle(WebViewFailure.StartFailed, exception);
        }
    }

    /// <summary>
    /// Returns whether <paramref name="exception"/> has one of the types that the WebView2 SDK throws for its own
    /// failures: a COM error, a user data folder that cannot be accessed, a WebView2 Runtime that lacks an interface
    /// that the SDK calls, a control that is unusable because the browser process exited.
    /// </summary>
    private static bool IsEngineFailure(Exception exception)
    {
        return exception is COMException
            or UnauthorizedAccessException
            or IOException
            or InvalidOperationException
            or ArgumentException
            or NotImplementedException
            or InvalidCastException;
    }

    private async Task CreateViewAsync()
    {
        // This method runs outside any HTTP request, at the start and at each recreation: the activity gives
        // its log records a trace ID of their own.
        using var activity = new Activity("Bravo.CreateWebView").Start();

        if (!File.Exists(Path.Combine(_options.ContentFolder, PageAddress.IndexFileName)))
        {
            Handle(WebViewFailure.ContentMissing, error: null);
            return;
        }

        if (await CreateEngineAsync().ConfigureAwait(true) is not { } engine)
        {
            return;
        }

        Restrict(engine.Settings);

        // Set before the navigation: the web UI reads prefers-color-scheme as soon as its script runs, before
        // it has the user options (web/main.ts).
        engine.Profile.PreferredColorScheme = ToColorScheme(_theme);
        engine.NavigationStarting += OnNavigationStarting;
        engine.FrameNavigationStarting += OnFrameNavigationStarting;
        engine.NewWindowRequested += OnNewWindowRequested;
        engine.PermissionRequested += OnPermissionRequested;
        engine.DownloadStarting += OnDownloadStarting;
        engine.BasicAuthenticationRequested += OnBasicAuthenticationRequested;
        engine.NavigationCompleted += OnNavigationCompleted;
        engine.ProcessFailed += OnProcessFailed;

        // The registration is awaited before the navigation: only a completed registration is sure to run the
        // script in the next document.
        // https://learn.microsoft.com/dotnet/api/microsoft.web.webview2.core.corewebview2.addscripttoexecuteondocumentcreatedasync
        var script = PageConnectionScript.Create(_apiAddress.GetAddress(), _apiToken.Value);
        _ = await engine.AddScriptToExecuteOnDocumentCreatedAsync(script).ConfigureAwait(true);
        if (_isDisposed)
        {
            return;
        }

        // Deny: a document of another origin cannot load the files of the web UI, not even as the source of a
        // script or of an image.
        engine.SetVirtualHostNameToFolderMapping(
            PageAddress.HostName,
            _options.ContentFolder,
            CoreWebView2HostResourceAccessKind.Deny);
        engine.Navigate(PageAddress.Start);
    }

    /// <summary>
    /// Returns the <see cref="CoreWebView2"/> of a new control, or <see langword="null"/> if this object was
    /// disposed in the meantime.
    /// </summary>
    private async Task<CoreWebView2?> CreateEngineAsync()
    {
        var options = new CoreWebView2EnvironmentOptions { AdditionalBrowserArguments = GetBrowserArguments() };
        var started = _timeProvider.GetTimestamp();
        while (true)
        {
            try
            {
                var environment = await CoreWebView2Environment
                    .CreateAsync(browserExecutableFolder: null, _options.UserDataFolder, options)
                    .ConfigureAwait(true);
                if (_isDisposed)
                {
                    return null;
                }

                // WebView2 raises BrowserProcessExited once the browser process has exited and released the user
                // data folder. The handler captures the environment, so that OnBrowserProcessExited can ignore
                // the event of an environment that a recreation has replaced.
                _environment = environment;
                environment.BrowserProcessExited += (_, e) => OnBrowserProcessExited(environment, e);

                // The control stays hidden until the first navigation completes (OnNavigationCompleted).
                // DefaultBackgroundColor alone can leave a white flicker before it takes effect:
                // https://learn.microsoft.com/dotnet/api/microsoft.web.webview2.core.corewebview2controller.defaultbackgroundcolor
                var view = new WebView2 { Dock = DockStyle.Fill, Visible = false, DefaultBackgroundColor = _backgroundColor };
                _view = view;
                _parent!.Controls.Add(view);
                await view.EnsureCoreWebView2Async(environment).ConfigureAwait(true);
                if (_isDisposed)
                {
                    return null;
                }

                LogEngineCreated(environment.BrowserVersionString);
                return view.CoreWebView2;
            }
            catch (COMException exception) when (exception.HResult == DataFolderInUse && _timeProvider.GetElapsedTime(started) < s_dataFolderWait)
            {
                // The creation fails with DataFolderInUse while the browser process of the previous run is still
                // exiting, if that run had other browser arguments: for example, after a restart that changed the
                // proxy settings. Microsoft's guidance is not to retry after this error. The retry is deliberate
                // here: the conflict ends when that process exits, so the environment and the control are created
                // again until s_dataFolderWait has elapsed.
                // https://learn.microsoft.com/microsoft-edge/webview2/reference/win32/icorewebview2environment
                LogDataFolderInUse();
                DisposeView();
                await Task.Delay(s_dataFolderRetryDelay, _timeProvider).ConfigureAwait(true);
                if (_isDisposed)
                {
                    return null;
                }
            }
        }
    }

    private string GetBrowserArguments()
    {
        if (_proxy.BrowserArguments is not { } proxyArguments)
        {
            return DisableTcpPortRandomization;
        }

        return $"{DisableTcpPortRandomization} {proxyArguments}";
    }

    private static CoreWebView2PreferredColorScheme ToColorScheme(Theme theme)
    {
        return theme switch
        {
            Theme.Auto => CoreWebView2PreferredColorScheme.Auto,
            Theme.Light => CoreWebView2PreferredColorScheme.Light,
            Theme.Dark => CoreWebView2PreferredColorScheme.Dark,
            _ => throw new ArgumentOutOfRangeException(nameof(theme), theme, "No color scheme for the theme."),
        };
    }

    /// <summary>
    /// Turns off every WebView2 feature that the web UI does not use.
    /// </summary>
    private void Restrict(CoreWebView2Settings settings)
    {
        // Turn a setting on only when the web UI needs it, and update
        // WebViewHostTests.Start_Settings_TurnOffWhatThePageDoesNotUse with it.

        // The web UI talks to the host over the HTTP API only, as it does in a browser, which has neither host
        // objects nor web messages.
        settings.AreHostObjectsAllowed = false;
        settings.IsWebMessageEnabled = false;
        settings.AreDefaultScriptDialogsEnabled = false;
        settings.AreDefaultContextMenusEnabled = false;
        settings.IsStatusBarEnabled = false;
        settings.IsPasswordAutosaveEnabled = false;
        settings.IsGeneralAutofillEnabled = false;
        settings.IsPinchZoomEnabled = false;
        settings.IsSwipeNavigationEnabled = false;

        // Microsoft Defender SmartScreen has no URL to check: navigation never leaves the origin of the web UI,
        // and every download is cancelled.
        settings.IsReputationCheckingRequired = false;

        // Only a development build has DevTools and the browser accelerator keys, such as F5, Ctrl+F and F12.
        // The keys for text editing and movement, such as Ctrl+C and Ctrl+V, work in every build.
        settings.AreDevToolsEnabled = _options.AreDeveloperToolsEnabled;
        settings.AreBrowserAcceleratorKeysEnabled = _options.AreDeveloperToolsEnabled;
    }

    private void OnNavigationStarting(object? sender, CoreWebView2NavigationStartingEventArgs e)
    {
        // Top-level navigation stays inside the origin of the web UI. The web UI opens an external link in the
        // default browser, through the API (POST /browser/open).
        e.Cancel = !PageAddress.Contains(e.Uri);
    }

    private void OnFrameNavigationStarting(object? sender, CoreWebView2NavigationStartingEventArgs e)
    {
        // A frame can also load an "about:" URL, such as about:blank or about:srcdoc. No server provides such a
        // document: its content comes from the document that created the frame.
        var isBlank = e.Uri.StartsWith("about:", StringComparison.OrdinalIgnoreCase);
        e.Cancel = !isBlank && !PageAddress.Contains(e.Uri);
    }

    private void OnNewWindowRequested(object? sender, CoreWebView2NewWindowRequestedEventArgs e)
    {
        // Handled, and NewWindow is not set: WebView2 opens no window.
        e.Handled = true;
    }

    private void OnPermissionRequested(object? sender, CoreWebView2PermissionRequestedEventArgs e)
    {
        // SavesInProfile = false: WebView2 does not store the answer in the profile, so a later version of the
        // application can answer the same request differently. When WebViewPermissionRule returns null, the event
        // arguments stay unchanged: State is Default, and WebView2 applies its default behavior, which normally
        // prompts the user.
        // https://learn.microsoft.com/dotnet/api/microsoft.web.webview2.core.corewebview2permissionstate
        if (WebViewPermissionRule.Decide(e.PermissionKind, e.Uri) is { } state)
        {
            e.State = state;
            e.SavesInProfile = false;
        }
    }

    private void OnDownloadStarting(object? sender, CoreWebView2DownloadStartingEventArgs e)
    {
        e.Cancel = true;
        e.Handled = true;
    }

    /// <summary>
    /// Handles the event that WebView2 raises when a server or a proxy requests authentication that WebView2 does
    /// not handle by itself.
    /// </summary>
    /// <remarks>
    /// Only the proxy used to reach the remote server of the web UI gets credentials, the ones that the user stored
    /// (see <see cref="WebViewProxy.GetCredential"/>). Every other request is cancelled.
    /// </remarks>
    private async void OnBasicAuthenticationRequested(object? sender, CoreWebView2BasicAuthenticationRequestedEventArgs e)
    {
        // No "using" on the deferral: Complete is called below, and disposing a completed deferral fails outside
        // this handler.
        var deferral = e.GetDeferral();
        try
        {
            // On the thread pool: GetCredential must not run on a UI thread.
            var credential = Uri.TryCreate(e.Uri, UriKind.Absolute, out var server)
                ? await Task.Run(() => _proxy.GetCredential(server)).ConfigureAwait(true)
                : null;
            if (credential is null)
            {
                // If a request is neither cancelled nor answered, WebView2 shows its own authentication dialog and
                // asks the user for a password.
                // https://learn.microsoft.com/dotnet/api/microsoft.web.webview2.core.corewebview2.basicauthenticationrequested
                e.Cancel = true;
                LogCredentialsNotGiven(server?.Host ?? "an address that is not valid");
            }
            else
            {
                e.Response.UserName = CredentialUserName.FromCredential(credential);
                e.Response.Password = credential.Password;
            }

            deferral.Complete();
        }
        catch (Exception exception) when (IsEngineFailure(exception))
        {
            // The control was closed while the credentials were looked for: nothing waits for the answer.
        }
    }

    private void OnNavigationCompleted(object? sender, CoreWebView2NavigationCompletedEventArgs e)
    {
        // The first completed navigation shows the control, which CreateEngineAsync created hidden.
        if (_view is { Visible: false } view)
        {
            view.Visible = true;
        }

        PageLoaded?.Invoke(this, EventArgs.Empty);
    }

    private void OnProcessFailed(object? sender, CoreWebView2ProcessFailedEventArgs e)
    {
        // The exit of the renderer process or of the browser process loses the state of the web UI, and is logged
        // as a warning. The other kinds are logged as information.
        var kind = e.ProcessFailedKind;
        var isLoss = kind is CoreWebView2ProcessFailedKind.RenderProcessExited
            or CoreWebView2ProcessFailedKind.BrowserProcessExited;
        LogProcessFailed(
            isLoss ? LogLevel.Warning : LogLevel.Information, kind, e.Reason, e.ExitCode, e.ProcessDescription);

        // Only RenderProcessExited is handled here. BrowserProcessExited is handled in OnBrowserProcessExited,
        // which WebView2 raises once the browser process has released the user data folder. For every other kind
        // the host does nothing: WebView2 restarts a GPU or a utility process by itself, and an unresponsive
        // renderer process is not fatal. FrameRenderProcessExited is ignored too: the host does not ask the web
        // UI to load the frame again.
        // https://learn.microsoft.com/microsoft-edge/webview2/concepts/process-related-events
        var failure = kind == CoreWebView2ProcessFailedKind.RenderProcessExited
            ? WebViewFailure.RenderProcessExited
            : WebViewFailure.Transient;
        Handle(failure, error: null);
    }

    private void OnBrowserProcessExited(CoreWebView2Environment environment, CoreWebView2BrowserProcessExitedEventArgs e)
    {
        // WebView2 raises this event for every exit of the browser process. A normal exit follows DisposeView:
        // only a failed exit is a failure. The event of an environment that was replaced is ignored.
        var hasFailed = e.BrowserProcessExitKind == CoreWebView2BrowserProcessExitKind.Failed;
        if (hasFailed && ReferenceEquals(environment, _environment))
        {
            Handle(WebViewFailure.BrowserProcessExited, error: null);
        }
    }

    private void Handle(WebViewFailure failure, Exception? error)
    {
        if (_isDisposed || _hasEnded)
        {
            return;
        }

        var decision = _policy.Decide(failure);
        switch (decision.Recovery)
        {
            case WebViewRecovery.None:
                break;
            case WebViewRecovery.Reload:
                LogRecovering(failure, decision.Recovery);
                Post(ReloadPage);
                break;
            case WebViewRecovery.Recreate:
                LogRecovering(failure, decision.Recovery);
                Post(RecreateView);
                break;
            case WebViewRecovery.End:
                _hasEnded = true;
                LogEnded(error, failure, decision.ExitCode);

                // A missing WebView2 runtime is an expected failure and is not sent as telemetry: the error message
                // tells the user to install the runtime.
                if (error is not null && failure != WebViewFailure.RuntimeMissing)
                {
                    _telemetry.Track(error);
                }

                var ended = new WebViewEndedEventArgs(failure, decision.ExitCode, error);
                Post(() => Ended?.Invoke(this, ended));
                break;
            default:
                throw new InvalidOperationException($"No action for the recovery {decision.Recovery}.");
        }
    }

    /// <summary>
    /// Runs the action on the UI thread after the current WebView2 event handler has returned.
    /// </summary>
    private void Post(Action action)
    {
        // The handler of Ended shows a modal dialog, and WebView2 does not support a modal dialog or a nested message
        // loop inside one of its event handlers. A recovery is posted too, so that the control is not reloaded or
        // disposed while one of its event handlers runs.
        // https://learn.microsoft.com/microsoft-edge/webview2/concepts/threading-model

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
        // Post runs this method later: skip the recovery if another failure has ended the application meanwhile.
        if (!_hasEnded)
        {
            Observe(ReloadPageAsync());
        }
    }

    private Task ReloadPageAsync()
    {
        _view?.CoreWebView2?.Reload();
        return Task.CompletedTask;
    }

    private void RecreateView()
    {
        if (!_hasEnded)
        {
            DisposeView();
            Observe(CreateViewAsync());
        }
    }

    private void DisposeView()
    {
        if (_view is not { } view)
        {
            return;
        }

        _view = null;
        _environment = null;
        view.Parent?.Controls.Remove(view);
        // Disposing the control closes its CoreWebView2. The browser process then exits, because no other control
        // uses it, and BrowserProcessExited reports a normal exit.
        view.Dispose();
    }
}
