using System;
using System.IO;
using System.Net;
using System.Net.Sockets;
using System.Threading.Tasks;
using Microsoft.Web.WebView2.Core;
using Xunit;

namespace Bravo.Tests.WebView;

public sealed class WebViewControlTests(WebViewFixture fixture) : IClassFixture<WebViewFixture>
{
    private readonly WebViewFixture _fixture = fixture;

    [Fact]
    public Task Source_ShowsPageAtAddressWithFragment() => UIThread.RunAsync(async () =>
    {
        using var window = ShowWindow();
        var webView = window.WebView;

        var completed = await webView.NavigateAsync(() => webView.Source = new Uri(_fixture.Address, "/#key=value"));

        Assert.True(completed.IsSuccess);
        Assert.Equal("Page", await webView.EvaluateAsync("document.title"));
        Assert.Equal("#key=value", await webView.EvaluateAsync("location.hash"));
    });

    [Fact]
    public Task Reload_LoadsPageAgainAndKeepsSessionStorage() => UIThread.RunAsync(async () =>
    {
        using var window = ShowWindow();
        var webView = window.WebView;
        await webView.NavigateAsync(() => webView.Source = _fixture.Address);
        await webView.ExecuteScriptAsync("sessionStorage.setItem('key', 'value')");

        await webView.NavigateAsync(webView.Reload);

        Assert.Equal("reload", await webView.EvaluateAsync("performance.getEntriesByType('navigation')[0].type"));
        Assert.Equal("value", await webView.EvaluateAsync("sessionStorage.getItem('key')"));
    });

    [Fact]
    public Task CreationProperties_KeepBrowserDataInUserDataFolder() => UIThread.RunAsync(async () =>
    {
        var userDataFolder = _fixture.CreateUserDataFolder();
        using var window = ShowWindow(userDataFolder);
        var webView = window.WebView;

        await webView.NavigateAsync(() => webView.Source = _fixture.Address);

        Assert.NotEmpty(Directory.EnumerateFileSystemEntries(userDataFolder));
    });

    [Fact]
    public Task CoreWebView2InitializationCompleted_AppliesSettingsToFirstPage() => UIThread.RunAsync(async () =>
    {
        using var window = ShowWindow();
        var webView = window.WebView;
        webView.CoreWebView2InitializationCompleted += (_, _) => webView.CoreWebView2.Settings.IsScriptEnabled = false;

        await webView.NavigateAsync(() => webView.Source = new Uri(_fixture.Address, "/script"));

        Assert.Equal("Unchanged", await webView.EvaluateAsync("document.title"));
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
        var initialization = await completed.Task.WithTimeout();

        Assert.False(initialization.IsSuccess);
        Assert.IsType<WebView2RuntimeNotFoundException>(initialization.InitializationException);
    });

    [Fact]
    public Task CoreWebView2InitializationCompleted_ReportsBrowserThatFailsToStart() => UIThread.RunAsync(async () =>
    {
        var userDataFolder = _fixture.CreateUserDataFolder();
        using var otherWindow = ShowWindow(userDataFolder);
        await otherWindow.WebView.NavigateAsync(() => otherWindow.WebView.Source = _fixture.Address);
        using var window = ShowWindow(userDataFolder);
        var webView = window.WebView;
        // A browser running on a folder refuses a web view that asks for the same folder with different options.
        webView.CreationProperties.Language = "it";
        var completed = new TaskCompletionSource<CoreWebView2InitializationCompletedEventArgs>();
        webView.CoreWebView2InitializationCompleted += (_, e) => completed.TrySetResult(e);

        webView.Source = _fixture.Address;
        var initialization = await completed.Task.WithTimeout();

        Assert.False(initialization.IsSuccess);
        Assert.NotNull(initialization.InitializationException);
        Assert.IsNotType<WebView2RuntimeNotFoundException>(initialization.InitializationException);
    });

    [Fact]
    public Task NavigationStarting_Cancel_KeepsCurrentPage() => UIThread.RunAsync(async () =>
    {
        using var window = ShowWindow();
        var webView = window.WebView;
        await webView.NavigateAsync(() => webView.Source = _fixture.Address);
        webView.NavigationStarting += (_, e) => e.Cancel = true;

        var completed = await webView.NavigateAsync(() => webView.Source = new Uri(_fixture.Address, "/script"));

        Assert.Equal(CoreWebView2WebErrorStatus.OperationCanceled, completed.WebErrorStatus);
        Assert.Equal("Page", await webView.EvaluateAsync("document.title"));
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

        await webView.NavigateAsync(() => webView.Source = new Uri(_fixture.Address, "/frame"));

        Assert.Equal(_fixture.Address.AbsoluteUri, frameAddress);
        Assert.Equal("", await webView.EvaluateAsync("document.querySelector('iframe').contentDocument.title"));
    });

    [Fact]
    public Task NewWindowRequested_Handled_OpensNoWindow() => UIThread.RunAsync(async () =>
    {
        using var window = ShowWindow();
        var webView = window.WebView;
        await webView.NavigateAsync(() => webView.Source = _fixture.Address);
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
        await webView.NavigateAsync(() => webView.Source = _fixture.Address);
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
        var download = await stopped.Task.WithTimeout();

        Assert.Equal(CoreWebView2DownloadInterruptReason.UserCanceled, download.InterruptReason);
        Assert.False(File.Exists(file));
    });

    [Fact]
    public Task PermissionRequested_Deny_RefusesPermission() => UIThread.RunAsync(async () =>
    {
        using var window = ShowWindow();
        var webView = window.WebView;
        await webView.NavigateAsync(() => webView.Source = _fixture.Address);
        CoreWebView2PermissionKind? requestedPermission = null;
        webView.PermissionRequested += (_, e) =>
        {
            requestedPermission = e.PermissionKind;
            e.State = CoreWebView2PermissionState.Deny;
        };
        var answered = new TaskCompletionSource();
        webView.CoreWebView2.DocumentTitleChanged += (_, _) => answered.TrySetResult();

        await webView.ExecuteScriptAsync("Notification.requestPermission().then(answer => document.title = answer)");
        await answered.Task.WithTimeout();

        Assert.Equal(CoreWebView2PermissionKind.Notifications, requestedPermission);
        Assert.Equal("denied", webView.CoreWebView2.DocumentTitle);
    });

    [Fact]
    public Task NavigationCompleted_ReportsStatusOfPageThatIsNotFound() => UIThread.RunAsync(async () =>
    {
        using var window = ShowWindow();
        var webView = window.WebView;

        var completed = await webView.NavigateAsync(() => webView.Source = new Uri(_fixture.Address, "/missing"));

        Assert.False(completed.IsSuccess);
        Assert.Equal(404, completed.HttpStatusCode);
    });

    [Fact]
    public Task NavigationCompleted_ReportsFailureWhenNothingListens() => UIThread.RunAsync(async () =>
    {
        using var window = ShowWindow();
        var webView = window.WebView;
        var address = new Uri($"http://127.0.0.1:{GetFreePort()}/");

        var completed = await webView.NavigateAsync(() => webView.Source = address);

        Assert.False(completed.IsSuccess);
        Assert.Equal(0, completed.HttpStatusCode);
    });

    [Fact]
    public Task ProcessTerminated_ReportsBrowserProcessThatEnds() => UIThread.RunAsync(async () =>
    {
        using var window = ShowWindow();
        var webView = window.WebView;
        await webView.NavigateAsync(() => webView.Source = _fixture.Address);
        var terminated = new TaskCompletionSource<CoreWebView2ProcessFailedEventArgs>();
        webView.ProcessTerminated += (_, e) => terminated.TrySetResult(e);

        webView.KillProcesses(CoreWebView2ProcessKind.Browser);
        var failure = await terminated.Task.WithTimeout();

        Assert.Equal(CoreWebView2ProcessFailedKind.BrowserProcessExited, failure.ProcessFailedKind);
    });

    [Fact]
    public Task ProcessTerminated_ReportsRendererProcessThatEnds() => UIThread.RunAsync(async () =>
    {
        using var window = ShowWindow();
        var webView = window.WebView;
        await webView.NavigateAsync(() => webView.Source = _fixture.Address);
        var terminated = new TaskCompletionSource<CoreWebView2ProcessFailedEventArgs>();
        webView.ProcessTerminated += (_, e) => terminated.TrySetResult(e);

        webView.KillProcesses(CoreWebView2ProcessKind.Renderer);
        var failure = await terminated.Task.WithTimeout();

        Assert.Equal(CoreWebView2ProcessFailedKind.RenderProcessExited, failure.ProcessFailedKind);
    });

    [Fact]
    public Task ProcessTerminated_IgnoresProcessThatWebView2StartsAgain() => UIThread.RunAsync(async () =>
    {
        using var window = ShowWindow();
        var webView = window.WebView;
        await webView.NavigateAsync(() => webView.Source = _fixture.Address);
        var isReported = false;
        webView.ProcessTerminated += (_, _) => isReported = true;
        // The control handles this event before the test does, because it subscribed first.
        var failed = new TaskCompletionSource<CoreWebView2ProcessFailedEventArgs>();
        webView.CoreWebView2.ProcessFailed += (_, e) => failed.TrySetResult(e);

        webView.KillProcesses(CoreWebView2ProcessKind.Utility);
        var failure = await failed.Task.WithTimeout();

        Assert.Equal(CoreWebView2ProcessFailedKind.UtilityProcessExited, failure.ProcessFailedKind);
        Assert.False(isReported);
    });

    [Fact]
    public Task Reload_ShowsPageAgainAfterRendererProcessEnds() => UIThread.RunAsync(async () =>
    {
        using var window = ShowWindow();
        var webView = window.WebView;
        await webView.NavigateAsync(() => webView.Source = _fixture.Address);
        var terminated = new TaskCompletionSource();
        webView.ProcessTerminated += (_, _) => terminated.TrySetResult();
        webView.KillProcesses(CoreWebView2ProcessKind.Renderer);
        await terminated.Task.WithTimeout();

        var completed = await webView.NavigateAsync(webView.Reload);

        Assert.True(completed.IsSuccess);
        Assert.Equal("Page", await webView.EvaluateAsync("document.title"));
    });

    private static int GetFreePort()
    {
        using var listener = new TcpListener(IPAddress.Loopback, 0);
        listener.Start();

        return ((IPEndPoint)listener.LocalEndpoint).Port;
    }

    private TestWindow ShowWindow(string? userDataFolder = null)
    {
        var window = new TestWindow(userDataFolder ?? _fixture.CreateUserDataFolder());
        window.Show();

        return window;
    }
}
