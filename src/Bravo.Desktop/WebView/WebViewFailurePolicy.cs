using System;
using System.Collections.Generic;

namespace Bravo.Desktop.WebView;

// The class references no WebView2 type, so its tests need no WebView2 Runtime.
/// <summary>
/// Decides what <see cref="WebViewHost"/> does after a WebView2 failure, and limits how many times it recovers
/// before the application ends.
/// </summary>
internal sealed class WebViewFailurePolicy(WebViewFailurePolicyOptions options, TimeProvider timeProvider)
{
    private readonly WebViewFailurePolicyOptions _options = options;
    private readonly TimeProvider _timeProvider = timeProvider;
    private readonly Queue<long> _recoveries = new();

    /// <summary>
    /// Returns the action for a failure that has just occurred.
    /// </summary>
    /// <remarks>
    /// The call changes state: each <see cref="WebViewRecovery.Reload"/> or <see cref="WebViewRecovery.Recreate"/>
    /// that it returns counts toward <see cref="WebViewFailurePolicyOptions.MaxRecoveries"/>.
    /// </remarks>
    public WebViewDecision Decide(WebViewFailure failure)
    {
        return failure switch
        {
            WebViewFailure.ContentMissing => WebViewDecision.End(ExitCode.UserInterfaceMissing),
            WebViewFailure.RuntimeMissing => WebViewDecision.End(ExitCode.WebViewRuntimeMissing),
            WebViewFailure.StartFailed => WebViewDecision.End(ExitCode.WebViewUnavailable),
            WebViewFailure.RenderProcessExited => Recover(WebViewRecovery.Reload),
            WebViewFailure.BrowserProcessExited => Recover(WebViewRecovery.Recreate),
            WebViewFailure.Transient => WebViewDecision.Continue(WebViewRecovery.None),
            _ => throw new ArgumentOutOfRangeException(nameof(failure), failure, message: null),
        };
    }

    private WebViewDecision Recover(WebViewRecovery recovery)
    {
        var now = _timeProvider.GetTimestamp();
        while (_recoveries.Count > 0 && _timeProvider.GetElapsedTime(_recoveries.Peek(), now) > _options.Period)
        {
            _ = _recoveries.Dequeue();
        }

        // Without a limit, a web UI that crashes at every load would be reloaded forever. Reloads and recreations
        // count together: the failure that follows MaxRecoveries recoveries within Period ends the application.
        if (_recoveries.Count >= _options.MaxRecoveries)
        {
            return WebViewDecision.End(ExitCode.WebViewFailed);
        }

        _recoveries.Enqueue(now);
        return WebViewDecision.Continue(recovery);
    }
}
