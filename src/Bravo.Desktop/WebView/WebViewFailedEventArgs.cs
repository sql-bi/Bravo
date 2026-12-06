using System;

namespace Bravo.Desktop.WebView;

/// <summary>
/// Provides data for the <see cref="WebViewManager.Failed"/> event.
/// </summary>
internal sealed class WebViewFailedEventArgs(WebViewFailure failure, Exception? exception) : EventArgs
{
    public WebViewFailure Failure { get; } = failure;

    /// <summary>
    /// Gets the exception that WebView2 threw, or <see langword="null"/> if the failure wasn't reported by an
    /// exception.
    /// </summary>
    public Exception? Exception { get; } = exception;
}
