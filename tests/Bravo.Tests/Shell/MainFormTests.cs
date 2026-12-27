using System;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;
using System.Windows.Forms;
using Bravo.Dialogs;
using Bravo.Host;
using Bravo.Shell;
using Bravo.Tests.Fakes;
using Bravo.Tests.Shared;
using Bravo.Tests.WebView;
using Microsoft.Extensions.FileProviders;
using Microsoft.Web.WebView2.Core;
using Xunit;

namespace Bravo.Tests.Shell;

public sealed class MainFormTests(MainFormFixture fixture) : IClassFixture<MainFormFixture>
{
    private readonly FakeDialogService _dialogService = new();
    private readonly MainFormFixture _fixture = fixture;

    [Fact]
    public Task Show_OpensHomePageWithApiKey() => UIThread.RunAsync(async () =>
    {
        using var window = CreateWindow();

        var webView = await window.ShowPageAsync();

        // The page draws its home screen only after its first API call succeeds, and that call needs the key.
        await webView.WaitUntilAsync("document.querySelector('.welcome') !== null");
        Assert.Equal("", await webView.EvaluateAsync("location.hash"));
        Assert.Equal(_fixture.ApiKey, await webView.EvaluateAsync("sessionStorage.getItem('bravo-api-key')"));
    });

    [Fact]
    public Task Show_KeepsSplashScreenUntilPageHasLoaded() => UIThread.RunAsync(async () =>
    {
        using var window = CreateWindow();
        var splashScreen = window.Controls.OfType<SplashScreen>().Single();
        var webView = window.GetWebView();
        var isOnTop = false;

        await webView.NavigateAsync(() =>
        {
            window.Show();
            isOnTop = splashScreen.Visible
                && window.Controls.GetChildIndex(splashScreen) < window.Controls.GetChildIndex(webView);
        });

        Assert.True(isOnTop);
        Assert.False(splashScreen.Visible);
    });

    [Fact]
    public Task Show_CentersWindowWithBravoTitle() => UIThread.RunAsync(() =>
    {
        using var window = CreateWindow();

        window.Show();

        var screen = Screen.FromControl(window).WorkingArea;
        Assert.Equal(Application.ProductName, window.Text);
        Assert.InRange(window.Left + (window.Width / 2) - (screen.Left + (screen.Width / 2)), -1, 1);
        Assert.InRange(window.Top + (window.Height / 2) - (screen.Top + (screen.Height / 2)), -1, 1);

        return Task.CompletedTask;
    });

    [Fact]
    public Task NavigationStarting_AllowsBravoOrigin() => UIThread.RunAsync(async () =>
    {
        using var window = CreateWindow();
        var webView = await window.ShowPageAsync();
        var isCanceled = true;
        // The window subscribed first, so it has already made its decision when this handler runs.
        webView.NavigationStarting += (_, e) => isCanceled = e.Cancel;

        var completed = await webView.NavigateAsync(() => _ = webView.ExecuteScriptAsync("location.reload()"));

        Assert.False(isCanceled);
        Assert.True(completed.IsSuccess);
    });

    [Theory]
    [InlineData("https://example.com/")]
    [InlineData("mailto:someone@example.com")]
    public Task NavigationStarting_CancelsOtherAddresses(string address) => UIThread.RunAsync(async () =>
    {
        using var window = CreateWindow();
        var webView = await window.ShowPageAsync();
        var isCanceled = false;
        webView.NavigationStarting += (_, e) =>
        {
            isCanceled = e.Cancel;
            // The window has already decided. Canceling here too keeps the test off the internet.
            e.Cancel = true;
        };

        await webView.NavigateAsync(
            () => _ = webView.ExecuteScriptAsync($"location.href = {JsonSerializer.Serialize(address)}"));

        Assert.True(isCanceled);
        // A canceled navigation doesn't count as a page that failed to load.
        await AssertShowsNoErrorAsync();
    });

    [Fact]
    public Task NewWindowRequested_OpensNoWindow() => UIThread.RunAsync(async () =>
    {
        using var window = CreateWindow();
        var webView = await window.ShowPageAsync();
        var isHandled = false;
        webView.NewWindowRequested += (_, e) =>
        {
            isHandled = e.Handled;
            // The window has already decided. Handling the request here too keeps the test from opening a window.
            e.Handled = true;
        };

        await webView.ExecuteScriptAsync("window.open('https://example.com/')");

        Assert.True(isHandled);
    });

    [Fact]
    public Task DownloadStarting_CancelsDownload() => UIThread.RunAsync(async () =>
    {
        using var window = CreateWindow();
        var webView = await window.ShowPageAsync();
        var file = Path.Combine(_fixture.CreateUserDataFolder(), "download.txt");
        var decision = new TaskCompletionSource<bool>();
        webView.DownloadStarting += (_, e) =>
        {
            decision.TrySetResult(e.Cancel);
            // If the window didn't cancel the download, this keeps the file out of the Downloads folder of whoever
            // runs the test.
            e.ResultFilePath = file;
            e.Cancel = true;
        };

        await webView.ExecuteScriptAsync(
            "{ const link = document.createElement('a'); link.href = URL.createObjectURL(new Blob(['download'])); "
                + "link.download = 'download.txt'; link.click(); }");

        Assert.True(await decision.Task.WithTimeout());
    });

    [Fact]
    public Task PermissionRequested_DeniesNotifications() => UIThread.RunAsync(async () =>
    {
        using var window = CreateWindow();
        var webView = await window.ShowPageAsync();
        var answered = new TaskCompletionSource();
        webView.CoreWebView2.DocumentTitleChanged += (_, _) => answered.TrySetResult();

        await webView.ExecuteScriptAsync("Notification.requestPermission().then(answer => document.title = answer)");
        await answered.Task.WithTimeout();

        Assert.Equal("denied", webView.CoreWebView2.DocumentTitle);
    });

    [Fact]
    public Task PermissionRequested_AllowsClipboardReadWithoutSavingAnswer() => UIThread.RunAsync(async () =>
    {
        using var window = CreateWindow();
        var webView = await window.ShowPageAsync();
        var savesInProfile = true;
        webView.PermissionRequested += (_, e) => savesInProfile = e.SavesInProfile;
        var answered = new TaskCompletionSource();
        webView.CoreWebView2.DocumentTitleChanged += (_, _) => answered.TrySetResult();
        // A page can read the clipboard only while it has focus, which a test window may not have.
        await webView.CoreWebView2.CallDevToolsProtocolMethodAsync(
            "Emulation.setFocusEmulationEnabled",
            """{ "enabled": true }""");

        await webView.ExecuteScriptAsync(
            "navigator.clipboard.readText().then(() => document.title = 'read', error => document.title = error.name)");
        await answered.Task.WithTimeout();

        Assert.Equal("read", webView.CoreWebView2.DocumentTitle);
        Assert.False(savesInProfile);
    });

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public Task CoreWebView2InitializationCompleted_TurnsOnBrowserToolsOnlyForDevelopers(
        bool areDeveloperToolsEnabled) => UIThread.RunAsync(async () =>
    {
        using var window = CreateWindow(options => options.AreDeveloperToolsEnabled = areDeveloperToolsEnabled);

        var webView = await window.ShowPageAsync();

        var settings = webView.CoreWebView2.Settings;
        Assert.Equal(areDeveloperToolsEnabled, settings.AreBrowserAcceleratorKeysEnabled);
        Assert.Equal(areDeveloperToolsEnabled, settings.AreDefaultContextMenusEnabled);
        Assert.Equal(areDeveloperToolsEnabled, settings.AreDefaultScriptDialogsEnabled);
        Assert.Equal(areDeveloperToolsEnabled, settings.AreDevToolsEnabled);
        Assert.False(settings.AreHostObjectsAllowed);
        Assert.False(settings.IsGeneralAutofillEnabled);
        Assert.False(settings.IsPasswordAutosaveEnabled);
        Assert.False(settings.IsPinchZoomEnabled);
        Assert.False(settings.IsStatusBarEnabled);
        Assert.False(settings.IsSwipeNavigationEnabled);
        Assert.False(settings.IsWebMessageEnabled);
        Assert.True(settings.IsZoomControlEnabled);
    });

    [Fact]
    public Task CoreWebView2InitializationCompleted_ShowsErrorAndClosesWhenRuntimeIsMissing() =>
        UIThread.RunAsync(async () =>
        {
            using var window = CreateWindow(options =>
            {
                var creationProperties = options.CreationProperties;
                creationProperties.BrowserExecutableFolder = Path.Combine(
                    creationProperties.UserDataFolder,
                    "NoRuntimeHere");
            });

            await AssertShowsErrorAndClosesAsync(window, window.Show, "WebView2 Runtime not found");
        });

    [Fact]
    public Task CoreWebView2InitializationCompleted_ShowsErrorAndClosesWhenBrowserFailsToStart() =>
        UIThread.RunAsync(async () =>
        {
            var userDataFolder = _fixture.CreateUserDataFolder();
            using var otherWindow = new TestWindow(userDataFolder);
            otherWindow.Show();
            await otherWindow.WebView.NavigateAsync(() => otherWindow.WebView.Source = _fixture.Address);
            using var window = CreateWindow(options =>
            {
                options.CreationProperties.UserDataFolder = userDataFolder;
                // A browser running on a folder refuses a web view that asks for the same folder with different
                // options.
                options.CreationProperties.Language = "it";
            });

            await AssertShowsErrorAndClosesAsync(window, window.Show, "browser start failed, 0x");
        });

    [Fact]
    public Task NavigationCompleted_ShowsErrorAndClosesWhenPageDoesNotLoad() => UIThread.RunAsync(async () =>
    {
        var cancellationToken = TestContext.Current.CancellationToken;
        await using var host = new BravoHostBuilder(TestHostOptions.Create()).Build();
        // Without the web UI's files, the host answers the page's request with 404.
        host.Environment.WebRootFileProvider = new NullFileProvider();
        await host.StartAsync(cancellationToken);
        using var window = CreateWindow(options => options.PageAddress = new Uri(host.Urls.Single()));

        await AssertShowsErrorAndClosesAsync(window, window.Show, "page not loaded, ");
        await host.StopAsync(cancellationToken);
    });

    [Theory]
    [InlineData(CoreWebView2ProcessKind.Browser, "BrowserProcessExited, ")]
    [InlineData(CoreWebView2ProcessKind.Renderer, "RenderProcessExited, ")]
    public Task ProcessTerminated_ShowsErrorAndCloses(CoreWebView2ProcessKind kind, string cause) =>
        UIThread.RunAsync(async () =>
        {
            using var window = CreateWindow();
            var webView = await window.ShowPageAsync();

            await AssertShowsErrorAndClosesAsync(
                window,
                () => webView.KillProcesses(kind),
                cause);
        });

    [Fact]
    public Task ProcessTerminated_ShowsNoSecondErrorWhileFirstIsOpen() => UIThread.RunAsync(async () =>
    {
        using var window = CreateWindow();
        var webView = await window.ShowPageAsync();
        _dialogService.WhileOpen = () =>
        {
            _dialogService.WhileOpen = null;
            var hasBrowserEnded = false;
            webView.ProcessTerminated += (_, _) => hasBrowserEnded = true;
            webView.KillProcesses(CoreWebView2ProcessKind.Browser);
            // An open dialog keeps handling the window's events.
            SpinWait.SpinUntil(
                () =>
                {
                    Application.DoEvents();
                    return hasBrowserEnded;
                },
                Wait.Timeout);
            Assert.True(hasBrowserEnded);
        };

        await AssertShowsErrorAndClosesAsync(
            window,
            () => webView.KillProcesses(CoreWebView2ProcessKind.Renderer),
            "RenderProcessExited, ");
    });

    [Fact]
    public Task ProcessFailed_KeepsWindowOpenWhenWebView2RestartsProcess() => UIThread.RunAsync(async () =>
    {
        using var window = CreateWindow();
        var webView = await window.ShowPageAsync();
        var isClosed = false;
        window.FormClosed += (_, _) => isClosed = true;
        // The window handles this event before the test does, because it subscribed first.
        var failed = new TaskCompletionSource<CoreWebView2ProcessFailedEventArgs>();
        webView.CoreWebView2.ProcessFailed += (_, e) => failed.TrySetResult(e);

        webView.KillProcesses(CoreWebView2ProcessKind.Utility);
        var failure = await failed.Task.WithTimeout();

        Assert.Equal(CoreWebView2ProcessFailedKind.UtilityProcessExited, failure.ProcessFailedKind);
        await AssertShowsNoErrorAsync();
        Assert.False(isClosed);
    });

    [Fact]
    public Task Close_ShowsNoErrorWhileBrowserStarts() => UIThread.RunAsync(async () =>
    {
        using var window = CreateWindow();
        var completed = new TaskCompletionSource<bool>();
        window.GetWebView().CoreWebView2InitializationCompleted += (_, e) => completed.TrySetResult(e.IsSuccess);

        window.Show();
        window.Close();
        var hasStarted = await completed.Task.WithTimeout();

        Assert.False(hasStarted);
        await AssertShowsNoErrorAsync();
    });

    [Fact]
    public Task Close_EndsBrowserProcesses() => UIThread.RunAsync(async () =>
    {
        using var window = CreateWindow();
        var webView = await window.ShowPageAsync();
        var processes = webView.CoreWebView2.Environment.GetProcessInfos();
        var processIds = processes.Select(process => process.ProcessId).ToArray();

        window.Close();

        await Wait.UntilAsync(() => !processIds.Any(IsRunning));
    });

    private static bool IsRunning(int processId)
    {
        try
        {
            using var process = Process.GetProcessById(processId);

            return !process.HasExited;
        }
        catch (ArgumentException)
        {
            return false;
        }
    }

    private async Task AssertShowsErrorAndClosesAsync(MainForm window, Action action, string expectedCause)
    {
        var closed = new TaskCompletionSource();
        window.FormClosed += (_, _) => closed.TrySetResult();

        action();
        await closed.Task.WithTimeout();

        var (owner, error) = Assert.Single(_dialogService.FatalErrors);
        Assert.Same(window, owner);
        Assert.StartsWith(expectedCause, error.Cause);
    }

    private async Task AssertShowsNoErrorAsync()
    {
        // The window shows its error only after the WebView2 event has returned. Yielding gives a pending error the
        // chance to appear.
        await Task.Yield();
        Assert.Empty(_dialogService.FatalErrors);
    }

    private MainForm CreateWindow(Action<MainFormOptions>? configure = null)
    {
        return _fixture.CreateWindow(_dialogService, configure);
    }
}
