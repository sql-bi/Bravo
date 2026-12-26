using System;
using System.Diagnostics;
using System.Linq;
using System.Text.Json;
using System.Threading.Tasks;
using Bravo.WebView;
using Microsoft.Web.WebView2.Core;
using Xunit;

namespace Bravo.Tests.WebView;

internal static class WebViewControlExtensions
{
    public static Task ClickAsync(this WebViewControl webView, string selector)
    {
        return webView.ExecuteScriptAsync($"document.querySelector('{selector}').click()");
    }

    public static async Task<string?> EvaluateAsync(this WebViewControl webView, string script)
    {
        var json = await webView.ExecuteScriptAsync(script);

        return JsonSerializer.Deserialize<string>(json);
    }

    public static async Task<bool> ExistsAsync(this WebViewControl webView, string selector)
    {
        return await webView.ExecuteScriptAsync($"document.querySelector('{selector}') !== null") == "true";
    }

    /// <summary>
    /// Determines whether an element has a state, such as hidden, disabled or checked.
    /// </summary>
    public static async Task<bool> HasStateAsync(this WebViewControl webView, string selector, string state)
    {
        return await webView.ExecuteScriptAsync($"document.querySelector('{selector}').{state}") == "true";
    }

    public static void KillProcesses(this WebViewControl webView, CoreWebView2ProcessKind kind)
    {
        var processes = webView.CoreWebView2.Environment.GetProcessInfos().Where(process => process.Kind == kind);

        Assert.NotEmpty(processes);
        foreach (var process in processes)
        {
            Process.GetProcessById(process.ProcessId).Kill();
        }
    }

    public static async Task<CoreWebView2NavigationCompletedEventArgs> NavigateAsync(
        this WebViewControl webView,
        Action navigate)
    {
        var completed = new TaskCompletionSource<CoreWebView2NavigationCompletedEventArgs>();
        webView.NavigationCompleted += OnNavigationCompleted;
        try
        {
            navigate();

            return await completed.Task.WithTimeout();
        }
        finally
        {
            webView.NavigationCompleted -= OnNavigationCompleted;
        }

        void OnNavigationCompleted(object? sender, CoreWebView2NavigationCompletedEventArgs e)
        {
            completed.TrySetResult(e);
        }
    }

    /// <summary>
    /// Waits for an element and returns its text.
    /// </summary>
    public static async Task<string?> ReadTextAsync(this WebViewControl webView, string selector)
    {
        await webView.WaitUntilAsync($"document.querySelector('{selector}') !== null");

        return await webView.EvaluateAsync($"document.querySelector('{selector}').innerText");
    }

    /// <summary>
    /// Records what the page's content security policy blocks in a policyViolations array of the page, which holds the
    /// name of the directive behind each violation. Reloads the page, so that the record also covers its startup.
    /// </summary>
    public static async Task RecordPolicyViolationsAsync(this WebViewControl webView)
    {
        await webView.CoreWebView2.AddScriptToExecuteOnDocumentCreatedAsync(
            "window.policyViolations = []; document.addEventListener('securitypolicyviolation', "
                + "e => policyViolations.push(e.effectiveDirective));");
        var completed = await webView.NavigateAsync(webView.Reload);

        Assert.True(completed.IsSuccess);
    }

    public static Task WaitUntilAsync(this WebViewControl webView, string condition)
    {
        return Wait.UntilAsync(async () => await webView.ExecuteScriptAsync(condition) == "true", condition);
    }
}
