using System;
using System.Drawing;
using System.Linq;
using System.Windows.Forms;
using Bravo.Dialogs;
using Bravo.Host;
using Bravo.WebView;
using Microsoft.AspNetCore.Hosting.Server;
using Microsoft.AspNetCore.Hosting.Server.Features;
using Microsoft.AspNetCore.Http.Features;
using Microsoft.Extensions.Options;
using Microsoft.Web.WebView2.Core;

namespace Bravo.Shell;

internal sealed class MainForm : Form
{
    // The page plays its help videos in a frame that embeds Vimeo's player.
    private static readonly Uri s_videoPlayerAddress = new("https://player.vimeo.com/");

    private readonly Uri _address;
    private readonly PictureBox _cover;
    private readonly IDialogService _dialogService;
    private readonly MainFormOptions _options;
    private readonly WebViewControl _webView;

    public MainForm(
        IServer server,
        IOptions<BravoHostOptions> hostOptions,
        IOptions<MainFormOptions> options,
        IDialogService dialogService)
    {
        _dialogService = dialogService;
        _options = options.Value;

        var hostAddress = server.Features.GetRequiredFeature<IServerAddressesFeature>().Addresses.Single();
        // The page reads the API key from the URL fragment, which browsers never send to the server.
        _address = new Uri(new Uri(hostAddress), "/#key=" + hostOptions.Value.ApiKey);

        var assembly = typeof(MainForm).Assembly;
        Icon = new Icon(assembly.GetManifestResourceStream("bravo.ico")!);
        StartPosition = FormStartPosition.WindowsDefaultBounds;
        Text = "Bravo for Power BI";

        _cover = new PictureBox
        {
            // The page's background color in the current theme, so the window doesn't change color when the page
            // appears.
            BackColor = Application.SystemColorMode == SystemColorMode.Dark
                ? Color.FromArgb(0x20, 0x20, 0x20)
                : Color.FromArgb(0xF3, 0xF3, 0xF3),
            Dock = DockStyle.Fill,
            Image = new Bitmap(assembly.GetManifestResourceStream("bravo.png")!),
            SizeMode = PictureBoxSizeMode.CenterImage,
        };
        _webView = new WebViewControl
        {
            CreationProperties = _options.CreationProperties,
            Dock = DockStyle.Fill,
        };
        _webView.CoreWebView2InitializationCompleted += OnCoreWebView2InitializationCompleted;
        _webView.DownloadStarting += OnDownloadStarting;
        _webView.FrameNavigationStarting += OnFrameNavigationStarting;
        _webView.NavigationCompleted += OnNavigationCompleted;
        _webView.NavigationStarting += OnNavigationStarting;
        _webView.NewWindowRequested += OnNewWindowRequested;
        _webView.PermissionRequested += OnPermissionRequested;
        _webView.ProcessTerminated += OnProcessTerminated;

        // The first control added is on top, so the cover hides the web view until the page has loaded.
        Controls.Add(_cover);
        Controls.Add(_webView);
    }

    protected override void OnLoad(EventArgs e)
    {
        base.OnLoad(e);

        // StartPosition can give the window either the size Windows chooses or a centered position, not both.
        CenterToScreen();
        // Start the browser here rather than in the constructor: WebView2 can report a failed start right away, and
        // showing the error needs the window's handle.
        _webView.Source = _address;
    }

    private static bool IsSameOrigin(string address, Uri origin)
    {
        return Uri.TryCreate(address, UriKind.Absolute, out var uri)
            && Uri.Compare(
                uri,
                origin,
                UriComponents.SchemeAndServer,
                UriFormat.Unescaped,
                StringComparison.OrdinalIgnoreCase) == 0;
    }

    private void OnCoreWebView2InitializationCompleted(object? sender, CoreWebView2InitializationCompletedEventArgs e)
    {
        if (e.IsSuccess)
        {
            var settings = _webView.CoreWebView2.Settings;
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

    private void OnFrameNavigationStarting(object? sender, CoreWebView2NavigationStartingEventArgs e)
    {
        // Besides frames from its own origin, the page uses empty frames (about:blank) and the help video player.
        e.Cancel = !(IsSameOrigin(e.Uri, _address)
            || IsSameOrigin(e.Uri, s_videoPlayerAddress)
            || e.Uri.StartsWith("about:", StringComparison.Ordinal));
    }

    private void OnNavigationCompleted(object? sender, CoreWebView2NavigationCompletedEventArgs e)
    {
        if (e.IsSuccess)
        {
            _cover.Hide();
        }
        // Navigations that OnNavigationStarting cancels also end up here. The current page is unaffected.
        else if (e.WebErrorStatus != CoreWebView2WebErrorStatus.OperationCanceled)
        {
            ShowFatalError(MainFormErrors.PageNotLoaded);
        }
    }

    private void OnNavigationStarting(object? sender, CoreWebView2NavigationStartingEventArgs e)
    {
        e.Cancel = !IsSameOrigin(e.Uri, _address);
    }

    private void OnNewWindowRequested(object? sender, CoreWebView2NewWindowRequestedEventArgs e)
    {
        e.Handled = true;
    }

    private void OnPermissionRequested(object? sender, CoreWebView2PermissionRequestedEventArgs e)
    {
        // The page reads the clipboard before showing any of its context menus, and shows none if it can't.
        var isAllowed = e.PermissionKind == CoreWebView2PermissionKind.ClipboardRead && IsSameOrigin(e.Uri, _address);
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

        // The cover hides whatever the browser now shows instead of the page, such as its own error page.
        _cover.Show();
        // WebView2 raises its events from inside a callback, where it doesn't allow modal dialogs. Show the error once
        // the event handler has returned.
        BeginInvoke(() =>
        {
            _dialogService.ShowFatalError(this, error);
            Close();
        });
    }
}
