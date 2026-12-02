namespace Bravo.Desktop.WebView;

/// <summary>
/// The action that <see cref="WebViewFailurePolicy"/> chose for a failure.
/// </summary>
/// <remarks>
/// <paramref name="ExitCode"/> is the exit code of the process, and is used only when <paramref name="Recovery"/>
/// is <see cref="WebViewRecovery.End"/>.
/// </remarks>
internal readonly record struct WebViewDecision(WebViewRecovery Recovery, int ExitCode)
{
    public static WebViewDecision Continue(WebViewRecovery recovery)
    {
        return new WebViewDecision(recovery, Desktop.ExitCode.Success);
    }

    public static WebViewDecision End(int exitCode)
    {
        return new WebViewDecision(WebViewRecovery.End, exitCode);
    }
}
