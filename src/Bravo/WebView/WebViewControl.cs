using System;
using Microsoft.Web.WebView2.Core;
using Microsoft.Web.WebView2.WinForms;

namespace Bravo.WebView;

/// <summary>
/// A WebView2 control that has events of its own for what WebView2 only reports on
/// <see cref="WebView2.CoreWebView2"/>. That object doesn't exist until the browser has started, so without these
/// events an application would have to wait until then to subscribe.
/// </summary>
internal sealed class WebViewControl : WebView2
{
    public WebViewControl()
    {
        CoreWebView2InitializationCompleted += OnCoreWebView2InitializationCompleted;
    }

    public event EventHandler<CoreWebView2DownloadStartingEventArgs>? DownloadStarting;

    public event EventHandler<CoreWebView2NavigationStartingEventArgs>? FrameNavigationStarting;

    public event EventHandler<CoreWebView2NewWindowRequestedEventArgs>? NewWindowRequested;

    public event EventHandler<CoreWebView2PermissionRequestedEventArgs>? PermissionRequested;

    /// <summary>
    /// Raised when the page is gone because the browser process or the page's renderer process has ended. After the
    /// renderer process ends, <see cref="WebView2.Reload"/> shows the page again. After the browser process ends,
    /// the control can't be used any more.
    /// </summary>
    public event EventHandler<CoreWebView2ProcessFailedEventArgs>? ProcessTerminated;

    private void OnCoreWebView2InitializationCompleted(object? sender, CoreWebView2InitializationCompletedEventArgs e)
    {
        if (!e.IsSuccess)
        {
            return;
        }

        CoreWebView2.DownloadStarting += OnDownloadStarting;
        CoreWebView2.FrameNavigationStarting += OnFrameNavigationStarting;
        CoreWebView2.NewWindowRequested += OnNewWindowRequested;
        CoreWebView2.PermissionRequested += OnPermissionRequested;
        CoreWebView2.ProcessFailed += OnProcessFailed;
    }

    private void OnDownloadStarting(object? sender, CoreWebView2DownloadStartingEventArgs e)
    {
        DownloadStarting?.Invoke(this, e);
    }

    private void OnFrameNavigationStarting(object? sender, CoreWebView2NavigationStartingEventArgs e)
    {
        FrameNavigationStarting?.Invoke(this, e);
    }

    private void OnNewWindowRequested(object? sender, CoreWebView2NewWindowRequestedEventArgs e)
    {
        NewWindowRequested?.Invoke(this, e);
    }

    private void OnPermissionRequested(object? sender, CoreWebView2PermissionRequestedEventArgs e)
    {
        PermissionRequested?.Invoke(this, e);
    }

    private void OnProcessFailed(object? sender, CoreWebView2ProcessFailedEventArgs e)
    {
        // WebView2 recovers on its own from the other failures it reports here, and a renderer that has stopped
        // responding may start responding again.
        if (e.ProcessFailedKind is CoreWebView2ProcessFailedKind.BrowserProcessExited
            or CoreWebView2ProcessFailedKind.RenderProcessExited)
        {
            ProcessTerminated?.Invoke(this, e);
        }
    }
}
