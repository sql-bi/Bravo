using System;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Net;
using System.Net.Sockets;
using System.Text.Json;
using System.Threading.Tasks;
using Bravo.WebView;
using Microsoft.Web.WebView2.Core;
using Xunit;

namespace Bravo.Tests.WebView;

public sealed class WebViewControlTests(WebViewFixture fixture) : IClassFixture<WebViewFixture>
{
    private static readonly TimeSpan s_timeout = TimeSpan.FromSeconds(30);

    private readonly WebViewFixture _fixture = fixture;

    [Fact]
    public Task Source_ShowsPageAtAddressWithFragment() => UIThread.RunAsync(async () =>
    {
        using var window = ShowWindow();
        var webView = window.WebView;

        var completed = await NavigateAsync(webView, () => webView.Source = new Uri(_fixture.Address, "/#key=value"));

        Assert.True(completed.IsSuccess);
        Assert.Equal("Page", await EvaluateAsync(webView, "document.title"));
        Assert.Equal("#key=value", await EvaluateAsync(webView, "location.hash"));
    });

    [Fact]
    public Task Reload_LoadsPageAgainAndKeepsSessionStorage() => UIThread.RunAsync(async () =>
    {
        using var window = ShowWindow();
        var webView = window.WebView;
        await NavigateAsync(webView, () => webView.Source = _fixture.Address);
        await webView.ExecuteScriptAsync("sessionStorage.setItem('key', 'value')");

        await NavigateAsync(webView, webView.Reload);

        Assert.Equal("reload", await EvaluateAsync(webView, "performance.getEntriesByType('navigation')[0].type"));
        Assert.Equal("value", await EvaluateAsync(webView, "sessionStorage.getItem('key')"));
    });

    [Fact]
    public Task CreationProperties_KeepBrowserDataInUserDataFolder() => UIThread.RunAsync(async () =>
    {
        var userDataFolder = _fixture.CreateUserDataFolder();
        using var window = ShowWindow(userDataFolder);
        var webView = window.WebView;

        await NavigateAsync(webView, () => webView.Source = _fixture.Address);

        Assert.NotEmpty(Directory.EnumerateFileSystemEntries(userDataFolder));
    });

    [Fact]
    public Task CoreWebView2InitializationCompleted_AppliesSettingsToFirstPage() => UIThread.RunAsync(async () =>
    {
        using var window = ShowWindow();
        var webView = window.WebView;
        webView.CoreWebView2InitializationCompleted += (_, _) => webView.CoreWebView2.Settings.IsScriptEnabled = false;

        await NavigateAsync(webView, () => webView.Source = new Uri(_fixture.Address, "/script"));

        Assert.Equal("Unchanged", await EvaluateAsync(webView, "document.title"));
    });

    [Fact]
    public Task CoreWebView2InitializationCompleted_ReportsMissingRuntime() => UIThread.RunAsync(async () =>
    {
        var userDataFolder = _fixture.CreateUserDataFolder();
        using var window = ShowWindow(userDataFolder);
        var webView = window.WebView;
        webView.CreationProperties.BrowserExecutableFolder = Path.Combine(userDataFolder, "NoRuntimeHere");
        var completed = new TaskCompletionSource<CoreWebView2InitializationCompletedEventArgs>();
        webView.CoreWebView2InitializationCompleted += (_, e) => completed.TrySetResult(e);

        webView.Source = _fixture.Address;
        var initialization = await WithTimeout(completed.Task);

        Assert.False(initialization.IsSuccess);
        Assert.IsType<WebView2RuntimeNotFoundException>(initialization.InitializationException);
    });

    [Fact]
    public Task CoreWebView2InitializationCompleted_ReportsBrowserThatFailsToStart() => UIThread.RunAsync(async () =>
    {
        var userDataFolder = _fixture.CreateUserDataFolder();
        using var otherWindow = ShowWindow(userDataFolder);
        await NavigateAsync(otherWindow.WebView, () => otherWindow.WebView.Source = _fixture.Address);
        using var window = ShowWindow(userDataFolder);
        var webView = window.WebView;
        // A browser that is running on a folder refuses a web view that asks for the same folder with other options.
        webView.CreationProperties.Language = "it";
        var completed = new TaskCompletionSource<CoreWebView2InitializationCompletedEventArgs>();
        webView.CoreWebView2InitializationCompleted += (_, e) => completed.TrySetResult(e);

        webView.Source = _fixture.Address;
        var initialization = await WithTimeout(completed.Task);

        Assert.False(initialization.IsSuccess);
        Assert.NotNull(initialization.InitializationException);
        Assert.IsNotType<WebView2RuntimeNotFoundException>(initialization.InitializationException);
    });

    [Fact]
    public Task NavigationStarting_Cancel_KeepsCurrentPage() => UIThread.RunAsync(async () =>
    {
        using var window = ShowWindow();
        var webView = window.WebView;
        await NavigateAsync(webView, () => webView.Source = _fixture.Address);
        webView.NavigationStarting += (_, e) => e.Cancel = true;

        var completed = await NavigateAsync(webView, () => webView.Source = new Uri(_fixture.Address, "/script"));

        Assert.Equal(CoreWebView2WebErrorStatus.OperationCanceled, completed.WebErrorStatus);
        Assert.Equal("Page", await EvaluateAsync(webView, "document.title"));
    });

    [Fact]
    public Task FrameNavigationStarting_Cancel_KeepsFrameEmpty() => UIThread.RunAsync(async () =>
    {
        using var window = ShowWindow();
        var webView = window.WebView;
        string? frameAddress = null;
        webView.FrameNavigationStarting += (_, e) =>
        {
            frameAddress = e.Uri;
            e.Cancel = true;
        };

        await NavigateAsync(webView, () => webView.Source = new Uri(_fixture.Address, "/frame"));

        Assert.Equal(_fixture.Address.AbsoluteUri, frameAddress);
        Assert.Equal("", await EvaluateAsync(webView, "document.querySelector('iframe').contentDocument.title"));
    });

    [Fact]
    public Task NewWindowRequested_Handled_OpensNoWindow() => UIThread.RunAsync(async () =>
    {
        using var window = ShowWindow();
        var webView = window.WebView;
        await NavigateAsync(webView, () => webView.Source = _fixture.Address);
        string? requestedAddress = null;
        webView.NewWindowRequested += (_, e) =>
        {
            requestedAddress = e.Uri;
            e.Handled = true;
        };

        var opened = await webView.ExecuteScriptAsync("window.open('/script') !== null");

        Assert.Equal(new Uri(_fixture.Address, "/script").AbsoluteUri, requestedAddress);
        Assert.Equal("false", opened);
    });

    [Fact]
    public Task DownloadStarting_Cancel_SavesNoFile() => UIThread.RunAsync(async () =>
    {
        var userDataFolder = _fixture.CreateUserDataFolder();
        using var window = ShowWindow(userDataFolder);
        var webView = window.WebView;
        await NavigateAsync(webView, () => webView.Source = _fixture.Address);
        var file = Path.Combine(userDataFolder, "download.bin");
        var stopped = new TaskCompletionSource<CoreWebView2DownloadOperation>();
        webView.DownloadStarting += (_, e) =>
        {
            // Otherwise a test that fails would leave the file in the Downloads folder of whoever runs it.
            e.ResultFilePath = file;
            e.Cancel = true;
            e.DownloadOperation.StateChanged += (_, _) => stopped.TrySetResult(e.DownloadOperation);
        };

        webView.CoreWebView2.Navigate(new Uri(_fixture.Address, "/download").AbsoluteUri);
        var download = await WithTimeout(stopped.Task);

        Assert.Equal(CoreWebView2DownloadInterruptReason.UserCanceled, download.InterruptReason);
        Assert.False(File.Exists(file));
    });

    [Fact]
    public Task PermissionRequested_Deny_RefusesPermission() => UIThread.RunAsync(async () =>
    {
        using var window = ShowWindow();
        var webView = window.WebView;
        await NavigateAsync(webView, () => webView.Source = _fixture.Address);
        CoreWebView2PermissionKind? requestedPermission = null;
        webView.PermissionRequested += (_, e) =>
        {
            requestedPermission = e.PermissionKind;
            e.State = CoreWebView2PermissionState.Deny;
        };
        var answered = new TaskCompletionSource();
        webView.CoreWebView2.DocumentTitleChanged += (_, _) => answered.TrySetResult();

        await webView.ExecuteScriptAsync("Notification.requestPermission().then(answer => document.title = answer)");
        await WithTimeout(answered.Task);

        Assert.Equal(CoreWebView2PermissionKind.Notifications, requestedPermission);
        Assert.Equal("denied", webView.CoreWebView2.DocumentTitle);
    });

    [Fact]
    public Task NavigationCompleted_ReportsStatusOfPageThatIsNotFound() => UIThread.RunAsync(async () =>
    {
        using var window = ShowWindow();
        var webView = window.WebView;

        var completed = await NavigateAsync(webView, () => webView.Source = new Uri(_fixture.Address, "/missing"));

        Assert.False(completed.IsSuccess);
        Assert.Equal(404, completed.HttpStatusCode);
    });

    [Fact]
    public Task NavigationCompleted_ReportsFailureWhenNothingListens() => UIThread.RunAsync(async () =>
    {
        using var window = ShowWindow();
        var webView = window.WebView;
        var address = new Uri($"http://127.0.0.1:{GetFreePort()}/");

        var completed = await NavigateAsync(webView, () => webView.Source = address);

        Assert.False(completed.IsSuccess);
        Assert.Equal(0, completed.HttpStatusCode);
    });

    [Fact]
    public Task ProcessTerminated_ReportsBrowserProcessThatEnds() => UIThread.RunAsync(async () =>
    {
        using var window = ShowWindow();
        var webView = window.WebView;
        await NavigateAsync(webView, () => webView.Source = _fixture.Address);
        var terminated = new TaskCompletionSource<CoreWebView2ProcessFailedEventArgs>();
        webView.ProcessTerminated += (_, e) => terminated.TrySetResult(e);

        KillProcesses(webView, CoreWebView2ProcessKind.Browser);
        var failure = await WithTimeout(terminated.Task);

        Assert.Equal(CoreWebView2ProcessFailedKind.BrowserProcessExited, failure.ProcessFailedKind);
    });

    [Fact]
    public Task ProcessTerminated_ReportsRendererProcessThatEnds() => UIThread.RunAsync(async () =>
    {
        using var window = ShowWindow();
        var webView = window.WebView;
        await NavigateAsync(webView, () => webView.Source = _fixture.Address);
        var terminated = new TaskCompletionSource<CoreWebView2ProcessFailedEventArgs>();
        webView.ProcessTerminated += (_, e) => terminated.TrySetResult(e);

        KillProcesses(webView, CoreWebView2ProcessKind.Renderer);
        var failure = await WithTimeout(terminated.Task);

        Assert.Equal(CoreWebView2ProcessFailedKind.RenderProcessExited, failure.ProcessFailedKind);
    });

    [Fact]
    public Task ProcessTerminated_IgnoresProcessThatWebView2StartsAgain() => UIThread.RunAsync(async () =>
    {
        using var window = ShowWindow();
        var webView = window.WebView;
        await NavigateAsync(webView, () => webView.Source = _fixture.Address);
        var isReported = false;
        webView.ProcessTerminated += (_, _) => isReported = true;
        // The control handles this event before the test does, because it subscribed first.
        var failed = new TaskCompletionSource<CoreWebView2ProcessFailedEventArgs>();
        webView.CoreWebView2.ProcessFailed += (_, e) => failed.TrySetResult(e);

        KillProcesses(webView, CoreWebView2ProcessKind.Utility);
        var failure = await WithTimeout(failed.Task);

        Assert.Equal(CoreWebView2ProcessFailedKind.UtilityProcessExited, failure.ProcessFailedKind);
        Assert.False(isReported);
    });

    [Fact]
    public Task Reload_ShowsPageAgainAfterRendererProcessEnds() => UIThread.RunAsync(async () =>
    {
        using var window = ShowWindow();
        var webView = window.WebView;
        await NavigateAsync(webView, () => webView.Source = _fixture.Address);
        var terminated = new TaskCompletionSource();
        webView.ProcessTerminated += (_, _) => terminated.TrySetResult();
        KillProcesses(webView, CoreWebView2ProcessKind.Renderer);
        await WithTimeout(terminated.Task);

        var completed = await NavigateAsync(webView, webView.Reload);

        Assert.True(completed.IsSuccess);
        Assert.Equal("Page", await EvaluateAsync(webView, "document.title"));
    });

    private static async Task<CoreWebView2NavigationCompletedEventArgs> NavigateAsync(
        WebViewControl webView,
        Action navigate)
    {
        var completed = new TaskCompletionSource<CoreWebView2NavigationCompletedEventArgs>();
        webView.NavigationCompleted += OnNavigationCompleted;
        try
        {
            navigate();

            return await WithTimeout(completed.Task);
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

    private static async Task<string?> EvaluateAsync(WebViewControl webView, string script)
    {
        var json = await webView.ExecuteScriptAsync(script);

        return JsonSerializer.Deserialize<string>(json);
    }

    private static void KillProcesses(WebViewControl webView, CoreWebView2ProcessKind kind)
    {
        var processes = webView.CoreWebView2.Environment.GetProcessInfos().Where(process => process.Kind == kind);

        Assert.NotEmpty(processes);
        foreach (var process in processes)
        {
            Process.GetProcessById(process.ProcessId).Kill();
        }
    }

    private static int GetFreePort()
    {
        using var listener = new TcpListener(IPAddress.Loopback, 0);
        listener.Start();

        return ((IPEndPoint)listener.LocalEndpoint).Port;
    }

    private static Task WithTimeout(Task task)
    {
        return task.WaitAsync(s_timeout, TestContext.Current.CancellationToken);
    }

    private static Task<T> WithTimeout<T>(Task<T> task)
    {
        return task.WaitAsync(s_timeout, TestContext.Current.CancellationToken);
    }

    private TestWindow ShowWindow(string? userDataFolder = null)
    {
        var window = new TestWindow(userDataFolder ?? _fixture.CreateUserDataFolder());
        window.Show();

        return window;
    }
}
