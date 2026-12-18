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
    public static async Task<string?> EvaluateAsync(this WebViewControl webView, string script)
    {
        var json = await webView.ExecuteScriptAsync(script);

        return JsonSerializer.Deserialize<string>(json);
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

    public static async Task WaitUntilAsync(this WebViewControl webView, string condition)
    {
        var stopwatch = Stopwatch.StartNew();
        while (await webView.ExecuteScriptAsync(condition) != "true")
        {
            Assert.True(
                stopwatch.Elapsed < TimeSpan.FromSeconds(30),
                $"This wasn't true after 30 seconds: {condition}");
            await Task.Delay(TimeSpan.FromMilliseconds(50), TestContext.Current.CancellationToken);
        }
    }
}
