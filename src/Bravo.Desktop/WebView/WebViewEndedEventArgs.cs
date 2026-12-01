using System;

namespace Bravo.Desktop.WebView;

/// <summary>
/// The data of <see cref="WebViewHost.Ended"/>: the failure that ends the application.
/// </summary>
internal sealed class WebViewEndedEventArgs(WebViewFailure failure, int exitCode, Exception? error) : EventArgs
{
    public WebViewFailure Failure { get; } = failure;

    public int ExitCode { get; } = exitCode;

    /// <summary>
    /// The exception that WebView2 threw, or <see langword="null"/> if the failure was not reported by an
    /// exception.
    /// </summary>
    public Exception? Error { get; } = error;
}
