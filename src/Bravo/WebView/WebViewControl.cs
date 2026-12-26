using System;
using Microsoft.Web.WebView2.Core;
using Microsoft.Web.WebView2.WinForms;

namespace Bravo.WebView;

/// <summary>
/// Represents a WebView2 control whose events are available before the browser starts. WebView2 itself has them only on
/// <see cref="WebView2.CoreWebView2"/>, which doesn't exist until then.
/// </summary>
internal sealed class WebViewControl : WebView2
{
    public WebViewControl()
    {
        CoreWebView2InitializationCompleted += OnCoreWebView2InitializationCompleted;
    }

    public event EventHandler<CoreWebView2DownloadStartingEventArgs>? DownloadStarting;

    public event EventHandler<CoreWebView2NewWindowRequestedEventArgs>? NewWindowRequested;

    public event EventHandler<CoreWebView2PermissionRequestedEventArgs>? PermissionRequested;

    /// <summary>
    /// Occurs when the page is gone because the browser process or the page's renderer process has ended.
    /// <see cref="WebView2.Reload"/> shows the page again only after the renderer process ends.
    /// </summary>
    public event EventHandler<CoreWebView2ProcessFailedEventArgs>? ProcessTerminated;

    private void OnCoreWebView2InitializationCompleted(object? sender, CoreWebView2InitializationCompletedEventArgs e)
    {
        if (!e.IsSuccess)
        {
            return;
        }

        CoreWebView2.DownloadStarting += OnDownloadStarting;
        CoreWebView2.NewWindowRequested += OnNewWindowRequested;
        CoreWebView2.PermissionRequested += OnPermissionRequested;
        CoreWebView2.ProcessFailed += OnProcessFailed;
    }

    private void OnDownloadStarting(object? sender, CoreWebView2DownloadStartingEventArgs e)
    {
        DownloadStarting?.Invoke(this, e);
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
        var isPageGone = e.ProcessFailedKind is CoreWebView2ProcessFailedKind.BrowserProcessExited
            or CoreWebView2ProcessFailedKind.RenderProcessExited;
        if (isPageGone)
        {
            ProcessTerminated?.Invoke(this, e);
        }
    }
}
