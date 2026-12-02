using System;
using System.Threading;
using System.Threading.Tasks;
using System.Windows.Forms;
using Bravo.Core.Browser;
using Bravo.Core.Settings;
using Bravo.Desktop.Interop;
using Bravo.Desktop.WebView;

namespace Bravo.Desktop.Shell;

internal sealed class MainWindow : Form, IMainWindow
{
    private readonly WebViewHost _webView;
    private readonly ShellExit _exit;
    private readonly IUserSettingsStore _settings;
    private readonly ISystemAppMode _systemAppMode;
    private readonly IBrowserLauncher _browserLauncher;
    private (Theme Theme, WindowColors Colors)? _appliedTheme;
    private volatile bool _closeRequested;

    public MainWindow(
        BuildIdentity identity,
        IWindowTitleSettings titleSettings,
        WebViewHost webView,
        ShellExit exit,
        IUserSettingsStore settings,
        ISystemAppMode systemAppMode,
        IBrowserLauncher browserLauncher)
    {
        _webView = webView;
        _exit = exit;
        _settings = settings;
        _systemAppMode = systemAppMode;
        _browserLauncher = browserLauncher;

        Text = identity.GetWindowTitle(titleSettings.IsVersionHidden);
        Icon = ProductIcon.Load();

        // Windows chooses the initial size, and OnLoad centers the window on the screen. The size and the
        // position are not saved between runs.
        StartPosition = FormStartPosition.WindowsDefaultBounds;

        // Apply the theme before the window is shown, so that its first paint already has the theme colors.
        ApplyTheme();

        _webView.Ended += OnWebViewEnded;

        // The web UI does not notify the window when the user changes the theme: it saves the user settings
        // through the API, and the store raises Changed.
        _settings.Changed += OnSettingsChanged;
    }

    public void RunMessageLoop()
    {
        Application.Run(this);
    }

    public void RequestClose()
    {
        // PostToWindow does nothing while the window has no handle. The flag keeps a request that arrives before
        // that: OnShown reads it and closes the window.
        _closeRequested = true;
        PostToWindow(Close);
    }

    public void BringToForeground()
    {
        PostToWindow(() => _ = WindowActivationInterop.RestoreAndActivate(Handle));
    }

    public async Task<T?> RunOnWindowAsync<T>(Func<nint, T?> action, CancellationToken cancellationToken)
        where T : class
    {
        if (!IsHandleCreated)
        {
            return null;
        }

        try
        {
            return await InvokeAsync(() => action(Handle), cancellationToken).ConfigureAwait(false);
        }
        catch (InvalidOperationException) when (!IsHandleCreated)
        {
            // The window was closed in the meantime.
            return null;
        }
    }

    protected override void OnHandleCreated(EventArgs e)
    {
        base.OnHandleCreated(e);

        // The dark title bar is an attribute of the window handle. Windows Forms can create the handle again:
        // clear the cached theme, so that ApplyTheme sets the attribute on the new handle.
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
        _webView.Start(this);
    }

    protected override void OnFormClosed(FormClosedEventArgs e)
    {
        // WebViewHost is disposed before base.OnFormClosed, so that the WebView2 control closes while the
        // handle of the window still exists.
        _settings.Changed -= OnSettingsChanged;
        _webView.Ended -= OnWebViewEnded;
        _webView.Dispose();
        base.OnFormClosed(e);
    }

    protected override void WndProc(ref Message m)
    {
        base.WndProc(ref m);

        // Every top-level window receives WM_SETTINGCHANGE when a system setting changes, the app mode included.
        // ApplyTheme reads the app mode again: with Theme.Auto the window follows it.
        if (ColorModeInterop.IsSettingChange(m.Msg))
        {
            // Posted, not called. Another thread or process sends this message, and COM does not allow an
            // outgoing call while a thread handles a sent message (RPC_E_CANTCALLOUT_ININPUTSYNCCALL).
            // ApplyTheme calls WebView2, which is a COM API.
            PostToWindow(ApplyTheme);
        }
    }

    private void OnSettingsChanged(object? sender, EventArgs e)
    {
        // IUserSettingsStore.Changed is raised on the thread that completed the save, a thread-pool thread of an API
        // request: ApplyTheme is posted to the UI thread.
        PostToWindow(ApplyTheme);
    }

    /// <summary>
    /// Applies the theme of the user settings to the background of the window, to its title bar and to WebView2.
    /// </summary>
    /// <remarks>
    /// Must run on the UI thread. Does nothing if the theme and its colors are already applied.
    /// </remarks>
    private void ApplyTheme()
    {
        var theme = _settings.Current.Theme;
        var colors = WindowColors.For(theme, _systemAppMode.IsDark);
        // Most of the notifications that call this method are about another setting.
        if (_appliedTheme == (theme, colors))
        {
            return;
        }

        _appliedTheme = (theme, colors);
        BackColor = colors.Background;
        _webView.ApplyTheme(theme, colors.Background);
        if (IsHandleCreated)
        {
            ApplyFrame(colors);
        }
    }

    private void ApplyFrame(WindowColors colors)
    {
        // TryUseDarkFrame returns false on a Windows version that has no dark title bar: the title bar then keeps
        // its color. A window that is not visible yet gets the new title bar when it is shown. A visible window
        // needs RedrawFrame on Windows 10, which does not redraw the title bar by itself.
        var isApplied = ColorModeInterop.TryUseDarkFrame(Handle, colors.IsDark);
        if (isApplied && Visible && !ColorModeInterop.RedrawsFrameItself)
        {
            ColorModeInterop.RedrawFrame(Handle, isActive: ActiveForm == this);
        }
    }

    private void OnWebViewEnded(object? sender, WebViewEndedEventArgs e)
    {
        _exit.Code = e.ExitCode;
        WebViewFailureDialog.Show(this, WebViewFailureMessage.For(e.Failure, e.Error), _browserLauncher);
        Close();
    }

    /// <summary>
    /// Queues an action to the UI thread.
    /// </summary>
    /// <remarks>
    /// Can be called from any thread. Does nothing when the window has no handle: it is not shown yet, or it has
    /// closed.
    /// </remarks>
    private void PostToWindow(Action action)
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
            // The window was closed in the meantime.
        }
    }
}
