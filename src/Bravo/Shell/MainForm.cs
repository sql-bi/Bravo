using System;
using System.Drawing;
using System.Windows.Forms;
using Bravo.Dialogs;
using Bravo.WebView;
using Microsoft.Extensions.Options;
using Microsoft.Web.WebView2.Core;

namespace Bravo.Shell;

internal sealed class MainForm : Form
{
    private readonly IDialogService _dialogService;
    private readonly MainFormOptions _options;
    private readonly SplashScreen _splashScreen;
    private readonly WebViewControl _webView;
    private bool _hasFatalError;

    public MainForm(IOptions<MainFormOptions> options, IDialogService dialogService)
    {
        _dialogService = dialogService;
        _options = options.Value;

        _splashScreen = new SplashScreen(_options.Theme)
        {
            Dock = DockStyle.Fill,
        };
        _webView = new WebViewControl
        {
            CreationProperties = _options.CreationProperties,
            Dock = DockStyle.Fill,
        };
        _webView.CoreWebView2InitializationCompleted += OnCoreWebView2InitializationCompleted;
        _webView.DownloadStarting += OnDownloadStarting;
        _webView.NavigationCompleted += OnNavigationCompleted;
        _webView.NavigationStarting += OnNavigationStarting;
        _webView.NewWindowRequested += OnNewWindowRequested;
        _webView.PermissionRequested += OnPermissionRequested;
        _webView.ProcessTerminated += OnProcessTerminated;

        Icon = new Icon(typeof(Program), "Assets.bravo.ico");
        StartPosition = FormStartPosition.WindowsDefaultBounds;
        Text = Application.ProductName;
        // The first control added is on top, so the splash screen hides the web view until the page has loaded.
        Controls.Add(_splashScreen);
        Controls.Add(_webView);
    }

    protected override void OnLoad(EventArgs e)
    {
        base.OnLoad(e);

        // StartPosition can give the window either the size Windows chooses or a centered position, not both.
        CenterToScreen();
        // Start the browser here rather than in the constructor: WebView2 can report a failed start right away, and
        // showing the error needs the window's handle.
        _webView.Source = _options.PageAddress;
    }

    /// <summary>
    /// Turns off the browser features that the page doesn't use. The shortcuts for editing text, such as Ctrl+C, aren't
    /// browser accelerator keys, so they always work.
    /// </summary>
    private void ConfigureBrowser(CoreWebView2Settings settings)
    {
        settings.AreBrowserAcceleratorKeysEnabled = _options.AreDeveloperToolsEnabled;
        settings.AreDefaultContextMenusEnabled = _options.AreDeveloperToolsEnabled;
        settings.AreDefaultScriptDialogsEnabled = _options.AreDeveloperToolsEnabled;
        settings.AreDevToolsEnabled = _options.AreDeveloperToolsEnabled;
        settings.AreHostObjectsAllowed = false;
        settings.IsGeneralAutofillEnabled = false;
        settings.IsPasswordAutosaveEnabled = false;
        settings.IsPinchZoomEnabled = false;
        settings.IsStatusBarEnabled = false;
        settings.IsSwipeNavigationEnabled = false;
        settings.IsWebMessageEnabled = false;
    }

    /// <summary>
    /// Determines whether an address has the same scheme, host and port as Bravo's page.
    /// </summary>
    private bool IsFromPageOrigin(string address)
    {
        return _options.PageAddress.IsBaseOf(address);
    }

    private void OnCoreWebView2InitializationCompleted(object? sender, CoreWebView2InitializationCompletedEventArgs e)
    {
        if (e.IsSuccess)
        {
            ConfigureBrowser(_webView.CoreWebView2.Settings);
        }
        else if (e.InitializationException is WebView2RuntimeNotFoundException)
        {
            ShowFatalError(MainFormErrors.RuntimeNotFound);
        }
        else
        {
            ShowFatalError(MainFormErrors.BrowserStartFailed);
        }
    }

    private void OnDownloadStarting(object? sender, CoreWebView2DownloadStartingEventArgs e)
    {
        e.Cancel = true;
    }

    private void OnNavigationCompleted(object? sender, CoreWebView2NavigationCompletedEventArgs e)
    {
        if (e.IsSuccess)
        {
            _splashScreen.Hide();
        }
        // Navigations that OnNavigationStarting cancels also end up here. The current page is unaffected.
        else if (e.WebErrorStatus != CoreWebView2WebErrorStatus.OperationCanceled)
        {
            ShowFatalError(MainFormErrors.PageNotLoaded);
        }
    }

    private void OnNavigationStarting(object? sender, CoreWebView2NavigationStartingEventArgs e)
    {
        e.Cancel = !IsFromPageOrigin(e.Uri);
    }

    private void OnNewWindowRequested(object? sender, CoreWebView2NewWindowRequestedEventArgs e)
    {
        e.Handled = true;
    }

    private void OnPermissionRequested(object? sender, CoreWebView2PermissionRequestedEventArgs e)
    {
        // The page reads the clipboard before showing any of its context menus, and shows none if it can't.
        var isAllowed = e.PermissionKind == CoreWebView2PermissionKind.ClipboardRead && IsFromPageOrigin(e.Uri);
        e.State = isAllowed ? CoreWebView2PermissionState.Allow : CoreWebView2PermissionState.Deny;
        // Don't let the browser remember the answer: it would save it for the page's origin, which changes every time
        // Bravo starts.
        e.SavesInProfile = false;
    }

    private void OnProcessTerminated(object? sender, CoreWebView2ProcessFailedEventArgs e)
    {
        ShowFatalError(MainFormErrors.BrowserTerminated);
    }

    private void ShowFatalError(FatalError error)
    {
        // Closing the window while the browser is starting makes the start fail. That isn't an error to report.
        if (Disposing || IsDisposed)
        {
            return;
        }

        // The browser can fail again while the dialog is open, but the first error already closes Bravo.
        if (_hasFatalError)
        {
            return;
        }

        _hasFatalError = true;

        // Hides whatever the browser now shows instead of the page, such as its own error page.
        _splashScreen.Show();
        // WebView2 raises its events from inside a callback, where it doesn't allow modal dialogs. Show the error once
        // the event handler has returned.
        BeginInvoke(() =>
        {
            _dialogService.ShowFatalError(this, error);
            Close();
        });
    }
}
