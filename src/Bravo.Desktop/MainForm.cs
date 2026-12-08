using System;
using System.ComponentModel;
using System.Drawing;
using System.IO;
using System.Security;
using System.Threading;
using System.Threading.Tasks;
using System.Windows.Forms;
using Bravo.Core.Browser;
using Bravo.Core.Hosting;
using Bravo.Core.Settings;
using Bravo.Desktop.WebView;
using Microsoft.Extensions.Options;
using Microsoft.Win32;
using Windows.Win32;
using Windows.Win32.Foundation;
using Windows.Win32.Graphics.Dwm;
using Windows.Win32.UI.WindowsAndMessaging;

namespace Bravo.Desktop;

/// <summary>
/// The application's main window, which displays the web UI in a WebView2 control.
/// </summary>
internal sealed class MainForm : Form, IMainForm
{
    /// <summary>
    /// The Microsoft download link for the Evergreen Bootstrapper, a small installer that downloads and
    /// installs the WebView2 Runtime for the computer's architecture. It's the link behind the "Get the Link"
    /// button at https://developer.microsoft.com/microsoft-edge/webview2.
    /// </summary>
    internal const string RuntimeDownloadUrl = "https://go.microsoft.com/fwlink/p/?LinkId=2124703";

    private const string RuntimeName = "Microsoft Edge WebView2 Runtime";

    // The registry value that holds the Windows app mode, which is the "default app mode" in the Windows color
    // settings. Application.SystemColorMode isn't used, because Windows Forms reads the app mode on Windows 11
    // only. Chromium, the browser engine of WebView2, reads the same value for prefers-color-scheme, so with
    // the Auto theme the title bar and the web UI have the same color scheme.
    // https://github.com/chromium/chromium/blob/main/ui/native_theme/os_settings_provider_win.cc
    private const string AppModeKeyName = @"HKEY_CURRENT_USER\Software\Microsoft\Windows\CurrentVersion\Themes\Personalize";
    private const string AppModeValueName = "AppsUseLightTheme";

    // The value of DWMWA_USE_IMMERSIVE_DARK_MODE on Windows 10 before version 2004. Microsoft doesn't document
    // it.
    private const DWMWINDOWATTRIBUTE UseImmersiveDarkModeBefore2004 = (DWMWINDOWATTRIBUTE)19;

    // The web UI background colors in the two color schemes, so that the form doesn't flash another
    // color before the web UI is rendered. They're @window-back-color and @window-back-color-dark in
    // web/css/colors.less. Change them together, or GetBackColor_AnyColorScheme_IsTheWebUIBackgroundColor fails.
    private static readonly Color s_lightBackColor = Color.FromArgb(0xF3, 0xF3, 0xF3);
    private static readonly Color s_darkBackColor = Color.FromArgb(0x20, 0x20, 0x20);

    private readonly WebViewManager _webViewManager;
    private readonly IUserSettingsStore _settings;
    private readonly IBrowserLauncher _browserLauncher;

    // Canceled when the form closes or is disposed. The source holds no resource to release, so it's never
    // disposed and its token can be read at any time.
    private readonly CancellationTokenSource _closedSource = new();
    private (Theme Theme, bool IsDarkMode)? _appliedTheme;
    private int _exitCode = ExitCode.Success;
    private volatile bool _closeRequested;

    public MainForm(
        BravoHostEnvironment environment,
        IOptions<MainFormOptions> options,
        WebViewManager webViewManager,
        IUserSettingsStore settings,
        IBrowserLauncher browserLauncher)
    {
        _webViewManager = webViewManager;
        _settings = settings;
        _browserLauncher = browserLauncher;

        Text = GetTitle(environment, options.Value.ShowVersion);
        Icon = ProductIcon.Load();

        // Let Windows choose the initial size. OnLoad centers the form. Size and position aren't saved between runs.
        StartPosition = FormStartPosition.WindowsDefaultBounds;

        _webViewManager.Failed += OnWebViewFailed;

        // The web UI doesn't notify the form when the user changes the theme. It saves the user settings through
        // the API, and the store raises Changed.
        _settings.Changed += OnSettingsChanged;
    }

    public int RunMessageLoop()
    {
        Application.Run(this);

        return _exitCode;
    }

    public void RequestClose()
    {
        // Remember a request that arrives before the handle is created. OnShown checks the flag and closes the form.
        _closeRequested = true;
        Post(Close);
    }

    public void BringToForeground()
    {
        Post(RestoreAndActivate);
    }

    public async Task<T?> InvokeAsync<T>(Func<nint, T?> callback, CancellationToken cancellationToken)
        where T : class
    {
        if (!IsHandleCreated)
        {
            return null;
        }

        // Windows Forms discards a callback that is still queued when the form closes, and it never completes
        // the task. Canceling the invocation when the form closes completes the task.
        using var invocation = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken, _closedSource.Token);
        try
        {
            return await base.InvokeAsync(() => callback(Handle), invocation.Token).ConfigureAwait(false);
        }
        catch (InvalidOperationException) when (!IsHandleCreated)
        {
            // The form closed after the check.
            return null;
        }
        catch (OperationCanceledException) when (!cancellationToken.IsCancellationRequested)
        {
            // The form closed before the callback ran.
            return null;
        }
    }

    /// <summary>
    /// Returns the main window title. A development build appends <c>[development build]</c> so that users can
    /// tell it apart from the installed application.
    /// </summary>
    internal static string GetTitle(BravoHostEnvironment environment, bool showVersion)
    {
        var title = showVersion
            ? $"{BravoHostEnvironment.ProductName} - v{environment.ApplicationVersion}"
            : BravoHostEnvironment.ProductName;

        return environment.IsDevelopment() ? $"{title} [development build]" : title;
    }

    /// <summary>
    /// Returns the process exit code for a WebView2 failure that ends the application.
    /// </summary>
    internal static int GetExitCode(WebViewFailure failure)
    {
        return failure switch
        {
            WebViewFailure.HostPageNotFound => ExitCode.UserInterfaceMissing,
            WebViewFailure.RuntimeNotFound => ExitCode.WebViewRuntimeMissing,
            WebViewFailure.InitializationFailed => ExitCode.WebViewUnavailable,
            WebViewFailure.RenderProcessExited or WebViewFailure.BrowserProcessExited => ExitCode.WebViewFailed,
            _ => throw new ArgumentOutOfRangeException(nameof(failure), failure, message: null),
        };
    }

    /// <summary>
    /// Creates the task dialog page that tells the user why the application is closing after a WebView2 failure
    /// and what to do about it. The dialog shows the text in English, whatever the web UI language is.
    /// </summary>
    internal static TaskDialogPage CreateFailurePage(WebViewFailure failure, Exception? exception)
    {
        const string product = BravoHostEnvironment.ProductName;
        var paragraphBreak = Environment.NewLine + Environment.NewLine;

        var (heading, text) = failure switch
        {
            WebViewFailure.HostPageNotFound => (
                $"Some {product} files are missing.",
                $"The files for the user interface weren't found. Install {product} again."),
            WebViewFailure.RuntimeNotFound => (
                $"{product} requires the {RuntimeName}.",
                $"The runtime displays the {product} user interface, and it isn't installed on this computer. "
                + $"Download it from Microsoft, run the installer, and then start {product} again."
                + $"{paragraphBreak}<a href=\"{RuntimeDownloadUrl}\">{RuntimeDownloadUrl}</a>"),
            WebViewFailure.InitializationFailed => (
                $"{product} couldn't start the {RuntimeName}.",
                "The runtime, which displays the user interface, might be damaged or out of date, or its data "
                + "folder can't be used."
                + (exception is null ? string.Empty : $"{paragraphBreak}{exception.GetType().FullName}: {exception.Message}")),
            WebViewFailure.RenderProcessExited or WebViewFailure.BrowserProcessExited => (
                $"The {product} user interface keeps stopping.",
                $"The {RuntimeName} stopped several times in a row, so {product} has to close. Start it again. "
                + "If the problem continues, restart your computer."),
            _ => throw new ArgumentOutOfRangeException(nameof(failure), failure, message: null),
        };

        return new TaskDialogPage
        {
            Caption = product,
            Heading = heading,
            Text = text,
            Icon = TaskDialogIcon.Error,
            AllowCancel = true,
            EnableLinks = failure == WebViewFailure.RuntimeNotFound,
            Buttons = { TaskDialogButton.Close },
        };
    }

    /// <summary>
    /// Opens the link that the user clicked in a task dialog page. If Windows can't open it, for example
    /// because no program is associated with the URL scheme, nothing happens, and the dialog still shows the URL.
    /// </summary>
    internal static void OpenLink(IBrowserLauncher browserLauncher, string url)
    {
        try
        {
            browserLauncher.Open(new Uri(url));
        }
        catch (Win32Exception)
        {
        }
    }

    /// <summary>
    /// Determines whether the specified theme is dark. <see cref="Theme.Auto"/> follows the Windows app mode.
    /// </summary>
    internal static bool IsDarkMode(Theme theme, bool isSystemDarkMode)
    {
        return theme switch
        {
            Theme.Light => false,
            Theme.Dark => true,
            Theme.Auto => isSystemDarkMode,
            _ => throw new ArgumentOutOfRangeException(nameof(theme), theme, "The theme is not supported."),
        };
    }

    /// <summary>
    /// Returns the background color of the form in the specified color scheme, which is the web UI background color.
    /// </summary>
    internal static Color GetBackColor(bool isDarkMode)
    {
        return isDarkMode ? s_darkBackColor : s_lightBackColor;
    }

    /// <summary>
    /// Determines whether the Windows app mode is dark. The registry is read on every call, because the user
    /// can change the app mode while the application is running.
    /// </summary>
    internal static bool IsSystemDarkMode()
    {
        try
        {
            return IsDarkModeValue(Registry.GetValue(AppModeKeyName, AppModeValueName, defaultValue: null));
        }
        catch (Exception exception) when (exception is SecurityException or IOException or UnauthorizedAccessException)
        {
            return false;
        }
    }

    /// <summary>
    /// Determines whether the specified value of the <c>AppsUseLightTheme</c> registry value means the dark app
    /// mode. Only a <c>REG_DWORD</c> of 0 does. A missing value means the light app mode.
    /// </summary>
    internal static bool IsDarkModeValue(object? value)
    {
        return value is 0;
    }

    /// <summary>
    /// Requests that the Desktop Window Manager draw the frame of a window, including its title bar, in the
    /// dark mode colors or in the light mode colors.
    /// </summary>
    /// <returns>
    /// <see langword="false"/> if this version of Windows doesn't support a dark title bar. The frame then keeps
    /// its colors.
    /// </returns>
    internal static unsafe bool TrySetTitleBarDarkMode(nint windowHandle, bool isDarkMode)
    {
        var window = (HWND)windowHandle;
        BOOL value = isDarkMode;
        var size = (uint)sizeof(BOOL);

        // Microsoft documents DWMWA_USE_IMMERSIVE_DARK_MODE from Windows 11 build 22000.
        // https://learn.microsoft.com/windows/win32/api/dwmapi/ne-dwmapi-dwmwindowattribute
        // Windows 10 accepts the same value from version 2004, and the value 19 before that. Qt sets the
        // attribute with the same two values in the same order.
        // https://github.com/qt/qtbase/blob/dev/src/plugins/platforms/windows/qwindowswindow.cpp
        var result = PInvoke.DwmSetWindowAttribute(window, DWMWINDOWATTRIBUTE.DWMWA_USE_IMMERSIVE_DARK_MODE, &value, size);
        if (result.Failed)
        {
            result = PInvoke.DwmSetWindowAttribute(window, UseImmersiveDarkModeBefore2004, &value, size);
        }

        return result.Succeeded;
    }

    /// <summary>
    /// Makes Windows 10 redraw the title bar of a visible window that belongs to the calling thread.
    /// </summary>
    /// <remarks>
    /// Windows 11 redraws the title bar when the dark mode attribute changes. Windows 10 keeps the previous
    /// title bar until the window's activation changes. Windows redraws the title bar when the window processes
    /// <c>WM_NCACTIVATE</c>, so the window is sent the message for the opposite of its activation state and
    /// then for its real state. Electron uses the same workaround.
    /// https://github.com/electron/electron/blob/main/shell/browser/ui/win/electron_desktop_window_tree_host_win.cc
    /// </remarks>
    internal static void RedrawTitleBar(nint windowHandle, bool isActive)
    {
        var window = (HWND)windowHandle;
        _ = PInvoke.SendMessage(window, PInvoke.WM_NCACTIVATE, new WPARAM(isActive ? 0u : 1u), default);
        _ = PInvoke.SendMessage(window, PInvoke.WM_NCACTIVATE, new WPARAM(isActive ? 1u : 0u), default);
    }

    protected override void OnHandleCreated(EventArgs e)
    {
        base.OnHandleCreated(e);

        // Apply the theme before the form is shown, so that its first paint has the theme colors. The dark title
        // bar is a window handle attribute, and Windows Forms can create the handle again, so clear the applied
        // theme to make ApplyTheme set the attribute on the new handle.
        _appliedTheme = null;
        ApplyTheme();
    }

    protected override void OnLoad(EventArgs e)
    {
        base.OnLoad(e);
        CenterToScreen();
    }

    protected override void OnShown(EventArgs e)
    {
        if (_closeRequested)
        {
            Close();
            return;
        }

        base.OnShown(e);

        // A Shown event handler can close the form.
        if (!IsDisposed)
        {
            _webViewManager.Start(this);
        }
    }

    protected override void Dispose(bool disposing)
    {
        if (disposing)
        {
            // Windows Forms disposes the form when it closes. The cleanup is here and not in OnFormClosed,
            // because a form that is disposed without being closed raises no FormClosed event.
            _closedSource.Cancel();
            _settings.Changed -= OnSettingsChanged;
            _webViewManager.Failed -= OnWebViewFailed;

            // Dispose the WebView2 control before calling the base method, while the form still has its
            // handle. Disposing the control aborts an initialization that is still in progress, which the
            // manager ignores.
            _webViewManager.Dispose();
        }

        base.Dispose(disposing);
    }

    protected override void WndProc(ref Message m)
    {
        base.WndProc(ref m);

        // Every top-level window receives WM_SETTINGCHANGE when a system setting changes, including the app
        // mode, which the Auto theme follows. ApplyTheme reads the app mode again and does nothing if it's
        // unchanged.
        if (m.Msg == (int)PInvoke.WM_SETTINGCHANGE)
        {
            // Post the call instead of making it here. Another thread or process sends this message, and COM
            // doesn't allow an outgoing call while a thread handles a sent message
            // (RPC_E_CANTCALLOUT_ININPUTSYNCCALL). ApplyTheme calls WebView2, which is a COM API.
            Post(ApplyTheme);
        }
    }

    private void OnSettingsChanged(object? sender, EventArgs e)
    {
        // The store raises Changed on the thread that completed the save, which is an API request thread.
        Post(ApplyTheme);
    }

    // Applies the theme from the user settings to the form's background, to its title bar, and to WebView2. It
    // does nothing if that theme is already applied. Call it on the UI thread, after the handle is created.
    private void ApplyTheme()
    {
        var theme = _settings.Current.Theme;
        var isDarkMode = IsDarkMode(theme, IsSystemDarkMode());
        if (_appliedTheme == (theme, isDarkMode))
        {
            return;
        }

        _appliedTheme = (theme, isDarkMode);
        BackColor = GetBackColor(isDarkMode);
        _webViewManager.SetTheme(theme, BackColor);

        // A form that isn't visible yet gets the new title bar when it's shown.
        var isSet = TrySetTitleBarDarkMode(Handle, isDarkMode);
        if (isSet && Visible && !OperatingSystem.IsWindowsVersionAtLeast(10, 0, 22000))
        {
            RedrawTitleBar(Handle, isActive: ActiveForm == this);
        }
    }

    private void OnWebViewFailed(object? sender, WebViewFailedEventArgs e)
    {
        _exitCode = GetExitCode(e.Failure);

        var page = CreateFailurePage(e.Failure, e.Exception);

        // The task dialog doesn't open a link itself. The launcher opens only a URL on a trusted site.
        page.LinkClicked += (_, link) => OpenLink(_browserLauncher, link.LinkHref);
        _ = TaskDialog.ShowDialog(this, page);

        // The form is already disposed if Windows asked the application to exit while the dialog was open.
        if (!IsDisposed)
        {
            Close();
        }
    }

    // Activate brings the form to the foreground only if this process may set the foreground window, for example
    // because the process that redirected its activation allowed it. Otherwise Windows flashes the taskbar button.
    private void RestoreAndActivate()
    {
        // SW_RESTORE restores the form to the size it had, maximized included. WindowState = Normal wouldn't.
        if (WindowState == FormWindowState.Minimized)
        {
            _ = PInvoke.ShowWindow((HWND)Handle, SHOW_WINDOW_CMD.SW_RESTORE);
        }

        Activate();
    }

    // Queues the action to the UI thread. This method is thread-safe. It does nothing if the form has no window
    // handle, because it isn't shown yet or it has closed.
    private void Post(Action action)
    {
        if (!IsHandleCreated)
        {
            return;
        }

        try
        {
            BeginInvoke(action);
        }
        catch (InvalidOperationException)
        {
            // The form has already closed.
        }
    }
}
