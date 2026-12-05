using System;
using System.IO;
using System.Runtime.InteropServices;
using System.Threading;
using System.Threading.Tasks;
using System.Windows.Forms;
using Bravo.Core.Hosting;
using Microsoft.Web.WebView2.Core;
using Microsoft.Web.WebView2.WinForms;

namespace Bravo.Desktop;

/// <summary>
/// The application's main window, which displays the web UI in a WebView2 control.
/// </summary>
internal sealed class MainForm : Form, IMainForm
{
    // WebView2 serves the web UI from the content directory under a virtual host name. This gives the web UI the
    // same origin on every run, so the data it keeps in localStorage survives a restart. The .invalid top-level
    // domain is reserved, so the name can't collide with a real site.
    // https://www.rfc-editor.org/rfc/rfc6761.html#section-6.4
    internal const string Origin = "https://" + HostName;

    private const string HostName = "bravo.invalid";
    private const string HostPage = Origin + "/index.html";

    private readonly BravoHostEnvironment _environment;

    // Canceled when the form closes or is disposed. The source holds no resource to release, so it's never
    // disposed and its token can be read at any time.
    private readonly CancellationTokenSource _closedSource = new();
    private WebView2? _webView;
    private volatile bool _closeRequested;

    public MainForm(BravoHostEnvironment environment)
    {
        _environment = environment;

        Text = GetTitle(environment, hideVersion: false);
        Icon = ProductIcon.Load();

        // Let Windows choose the initial size. OnLoad centers the form. Size and position aren't saved between runs.
        StartPosition = FormStartPosition.WindowsDefaultBounds;
    }

    public void RunMessageLoop()
    {
        Application.Run(this);
    }

    public void RequestClose()
    {
        // Remember a request that arrives before the handle is created. OnShown checks the flag and closes the form.
        _closeRequested = true;
        if (!IsHandleCreated)
        {
            return;
        }

        try
        {
            BeginInvoke(Close);
        }
        catch (InvalidOperationException)
        {
            // The form has already closed.
        }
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
    internal static string GetTitle(BravoHostEnvironment environment, bool hideVersion)
    {
        var title = hideVersion
            ? BravoHostEnvironment.ProductName
            : $"{BravoHostEnvironment.ProductName} - v{environment.ApplicationVersion}";

        return environment.IsDevelopment() ? $"{title} [development build]" : title;
    }

    protected override void OnLoad(EventArgs e)
    {
        base.OnLoad(e);
        CenterToScreen();
    }

    // This method is async void, so an exception it throws propagates out of the message loop. Program sets the
    // unhandled exception mode that makes Windows Forms rethrow it instead of showing a dialog box.
    protected override async void OnShown(EventArgs e)
    {
        if (_closeRequested)
        {
            Close();
            return;
        }

        base.OnShown(e);
        await ShowWebUIAsync().ConfigureAwait(true);
    }

    protected override void OnFormClosed(FormClosedEventArgs e)
    {
        // Dispose the WebView2 control before calling the base method, while the form still has its handle.
        _closedSource.Cancel();
        _webView?.Dispose();
        _webView = null;
        base.OnFormClosed(e);
    }

    protected override void Dispose(bool disposing)
    {
        if (disposing)
        {
            // A form that is disposed without being closed raises no FormClosed event.
            _closedSource.Cancel();
        }

        base.Dispose(disposing);
    }

    private async Task ShowWebUIAsync()
    {
        var userDataFolder = Path.Combine(_environment.AppDataDirectory, "WebView2");
        var webViewEnvironment = await CoreWebView2Environment
            .CreateAsync(browserExecutableFolder: null, userDataFolder)
            .ConfigureAwait(true);
        if (IsDisposed)
        {
            return;
        }

        _webView = new WebView2 { Dock = DockStyle.Fill };
        Controls.Add(_webView);
        try
        {
            await _webView.EnsureCoreWebView2Async(webViewEnvironment).ConfigureAwait(true);
        }
        catch (COMException) when (_closedSource.IsCancellationRequested)
        {
            // Closing the form disposes the control, which aborts an initialization that is still in progress.
            return;
        }

        if (IsDisposed || _webView?.CoreWebView2 is not { } coreWebView)
        {
            return;
        }

        // Deny cross-origin access so that documents from other origins can't load the web UI files.
        coreWebView.SetVirtualHostNameToFolderMapping(
            HostName,
            Path.Combine(_environment.ContentRootPath, "wwwroot"),
            CoreWebView2HostResourceAccessKind.Deny);
        coreWebView.Navigate(HostPage);
    }
}
