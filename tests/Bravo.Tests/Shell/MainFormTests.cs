using System;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Text.Json;
using System.Threading.Tasks;
using System.Windows.Forms;
using Bravo.Host;
using Bravo.Shell;
using Bravo.Tests.Fakes;
using Bravo.Tests.WebView;
using Bravo.WebView;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.FileProviders;
using Microsoft.Extensions.Options;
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

        var webView = await ShowPageAsync(window);

        // The page draws its home screen only after its first API call succeeds, and that call needs the key.
        await WaitUntilAsync(
            async () => await webView.ExecuteScriptAsync("document.querySelector('.welcome') !== null") == "true");
        Assert.Equal("", await webView.EvaluateAsync("location.hash"));
        Assert.Equal(_fixture.ApiKey, await webView.EvaluateAsync("sessionStorage.getItem('bravo-api-key')"));
    });

    [Fact]
    public Task Show_CoversPageUntilItHasLoaded() => UIThread.RunAsync(async () =>
    {
        using var window = CreateWindow();
        var cover = window.Controls.OfType<PictureBox>().Single();
        var webView = GetWebView(window);
        var isCovered = false;

        await webView.NavigateAsync(() =>
        {
            window.Show();
            isCovered = cover.Visible && window.Controls.GetChildIndex(cover) < window.Controls.GetChildIndex(webView);
        });

        Assert.True(isCovered);
        Assert.False(cover.Visible);
    });

    [Fact]
    public Task Show_CentersWindowWithBravoTitle() => UIThread.RunAsync(() =>
    {
        using var window = CreateWindow();

        window.Show();

        var screen = Screen.FromControl(window).WorkingArea;
        Assert.Equal("Bravo for Power BI", window.Text);
        Assert.InRange(window.Left + (window.Width / 2) - (screen.Left + (screen.Width / 2)), -1, 1);
        Assert.InRange(window.Top + (window.Height / 2) - (screen.Top + (screen.Height / 2)), -1, 1);

        return Task.CompletedTask;
    });

    [Fact]
    public Task NavigationStarting_BravoOrigin_IsAllowed() => UIThread.RunAsync(async () =>
    {
        using var window = CreateWindow();
        var webView = await ShowPageAsync(window);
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
    public Task NavigationStarting_OtherAddress_IsCanceled(string address) => UIThread.RunAsync(async () =>
    {
        using var window = CreateWindow();
        var webView = await ShowPageAsync(window);
        var isCanceled = false;
        webView.NavigationStarting += (_, e) =>
        {
            isCanceled = e.Cancel;
            // The window has already decided. Canceling here too keeps the test off the internet.
            e.Cancel = true;
        };

        await webView.NavigateAsync(
            () => _ = webView.ExecuteScriptAsync($"location.href = {JsonSerializer.Serialize(address)}"));
        // The window shows its error only after the WebView2 event has returned. Yielding gives a pending error the
        // chance to appear before the assertions.
        await Task.Yield();

        Assert.True(isCanceled);
        // A canceled navigation doesn't count as a page that failed to load.
        Assert.Empty(_dialogService.Errors);
    });

    [Theory]
    [InlineData("/", false)]
    [InlineData("about:blank", false)]
    [InlineData("https://player.vimeo.com/video/763673584", false)]
    [InlineData("http://player.vimeo.com/video/763673584", true)]
    [InlineData("https://vimeo.com/763673584", true)]
    [InlineData("https://example.com/", true)]
    public Task FrameNavigationStarting_AllowsOnlyBravoEmptyFramesAndVideoPlayer(string address, bool isCanceled) =>
        UIThread.RunAsync(async () =>
        {
            using var window = CreateWindow();
            var webView = await ShowPageAsync(window);
            var frameAddress = new Uri(_fixture.Address, address).AbsoluteUri;
            var decision = new TaskCompletionSource<bool>();
            webView.FrameNavigationStarting += (_, e) =>
            {
                if (e.Uri == frameAddress)
                {
                    decision.TrySetResult(e.Cancel);
                }

                // The window has already decided. Canceling here too keeps the test off the internet.
                e.Cancel = true;
            };

            await webView.ExecuteScriptAsync(
                $"{{ const frame = document.createElement('iframe'); frame.src = {JsonSerializer.Serialize(address)}; "
                    + "document.body.append(frame); }");

            Assert.Equal(isCanceled, await decision.Task.WithTimeout());
        });

    [Fact]
    public Task NewWindowRequested_OpensNoWindow() => UIThread.RunAsync(async () =>
    {
        using var window = CreateWindow();
        var webView = await ShowPageAsync(window);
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
        var webView = await ShowPageAsync(window);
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
    public Task PermissionRequested_Notifications_AreDenied() => UIThread.RunAsync(async () =>
    {
        using var window = CreateWindow();
        var webView = await ShowPageAsync(window);
        var answered = new TaskCompletionSource();
        webView.CoreWebView2.DocumentTitleChanged += (_, _) => answered.TrySetResult();

        await webView.ExecuteScriptAsync("Notification.requestPermission().then(answer => document.title = answer)");
        await answered.Task.WithTimeout();

        Assert.Equal("denied", webView.CoreWebView2.DocumentTitle);
    });

    [Fact]
    public Task PermissionRequested_ClipboardRead_IsAllowedButNotSaved() => UIThread.RunAsync(async () =>
    {
        using var window = CreateWindow();
        var webView = await ShowPageAsync(window);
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

        var webView = await ShowPageAsync(window);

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
    public Task CoreWebView2InitializationCompleted_MissingRuntime_ShowsErrorWithDownloadLinkAndCloses() =>
        UIThread.RunAsync(async () =>
        {
            using var window = CreateWindow(options =>
            {
                var creationProperties = options.CreationProperties;
                creationProperties.BrowserExecutableFolder = Path.Combine(
                    creationProperties.UserDataFolder,
                    "NoRuntimeHere");
            });
            var closed = WaitForCloseAsync(window);

            window.Show();
            await closed;

            var error = Assert.Single(_dialogService.Errors);
            Assert.Same(window, error.Owner);
            Assert.Equal("Bravo needs the WebView2 Runtime", error.Heading);
            Assert.Equal(new Uri("https://go.microsoft.com/fwlink/p/?LinkId=2124703"), error.LinkAddress);
        });

    [Fact]
    public Task CoreWebView2InitializationCompleted_BrowserThatFailsToStart_ShowsErrorAndCloses() =>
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
            var closed = WaitForCloseAsync(window);

            window.Show();
            await closed;

            var error = Assert.Single(_dialogService.Errors);
            Assert.Same(window, error.Owner);
            Assert.Equal("Bravo can't start", error.Heading);
        });

    [Fact]
    public Task NavigationCompleted_PageThatDoesNotLoad_ShowsErrorAndCloses() => UIThread.RunAsync(async () =>
    {
        var cancellationToken = TestContext.Current.CancellationToken;
        await using var host = BravoHost.Create();
        // Without the web UI's files, the host answers the page's request with 404.
        host.Environment.WebRootFileProvider = new NullFileProvider();
        await host.StartAsync(cancellationToken);
        using var window = CreateWindow(host.Services);
        var closed = WaitForCloseAsync(window);

        window.Show();
        await closed;

        var error = Assert.Single(_dialogService.Errors);
        Assert.Same(window, error.Owner);
        Assert.Equal("Bravo can't start", error.Heading);
        await host.StopAsync(cancellationToken);
    });

    [Theory]
    [InlineData(CoreWebView2ProcessKind.Browser)]
    [InlineData(CoreWebView2ProcessKind.Renderer)]
    public Task ProcessTerminated_ShowsErrorAndCloses(CoreWebView2ProcessKind kind) => UIThread.RunAsync(async () =>
    {
        using var window = CreateWindow();
        var webView = await ShowPageAsync(window);
        var closed = WaitForCloseAsync(window);

        webView.KillProcesses(kind);
        await closed;

        var error = Assert.Single(_dialogService.Errors);
        Assert.Same(window, error.Owner);
        Assert.Equal("Bravo needs to close", error.Heading);
    });

    [Fact]
    public Task ProcessFailed_ProcessThatWebView2StartsAgain_KeepsWindowOpen() => UIThread.RunAsync(async () =>
    {
        using var window = CreateWindow();
        var webView = await ShowPageAsync(window);
        var isClosed = false;
        window.FormClosed += (_, _) => isClosed = true;
        // The window handles this event before the test does, because it subscribed first.
        var failed = new TaskCompletionSource<CoreWebView2ProcessFailedEventArgs>();
        webView.CoreWebView2.ProcessFailed += (_, e) => failed.TrySetResult(e);

        webView.KillProcesses(CoreWebView2ProcessKind.Utility);
        var failure = await failed.Task.WithTimeout();
        // The window shows its error only after the WebView2 event has returned. Yielding gives a pending error the
        // chance to appear before the assertions.
        await Task.Yield();

        Assert.Equal(CoreWebView2ProcessFailedKind.UtilityProcessExited, failure.ProcessFailedKind);
        Assert.Empty(_dialogService.Errors);
        Assert.False(isClosed);
    });

    [Fact]
    public Task Close_WhileBrowserStarts_ShowsNoError() => UIThread.RunAsync(async () =>
    {
        using var window = CreateWindow();
        var hasFailedToStart = false;
        GetWebView(window).CoreWebView2InitializationCompleted += (_, e) => hasFailedToStart = !e.IsSuccess;

        window.Show();
        window.Close();
        // Long enough for an error that the window deferred to appear.
        await Task.Delay(TimeSpan.FromMilliseconds(200), TestContext.Current.CancellationToken);

        Assert.True(hasFailedToStart);
        Assert.Empty(_dialogService.Errors);
    });

    [Fact]
    public Task Close_EndsBrowserProcesses() => UIThread.RunAsync(async () =>
    {
        using var window = CreateWindow();
        var webView = await ShowPageAsync(window);
        var processes = webView.CoreWebView2.Environment.GetProcessInfos();
        var processIds = processes.Select(process => process.ProcessId).ToArray();

        window.Close();

        await WaitUntilAsync(() => Task.FromResult(!processIds.Any(IsRunning)));
    });

    private static WebViewControl GetWebView(MainForm window)
    {
        return window.Controls.OfType<WebViewControl>().Single();
    }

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

    private static async Task<WebViewControl> ShowPageAsync(MainForm window)
    {
        var webView = GetWebView(window);
        var completed = await webView.NavigateAsync(window.Show);

        Assert.True(completed.IsSuccess);

        return webView;
    }

    private static Task WaitForCloseAsync(MainForm window)
    {
        var closed = new TaskCompletionSource();
        window.FormClosed += (_, _) => closed.TrySetResult();

        return closed.Task.WithTimeout();
    }

    private static async Task WaitUntilAsync(Func<Task<bool>> condition)
    {
        var stopwatch = Stopwatch.StartNew();
        while (!await condition())
        {
            Assert.True(stopwatch.Elapsed < TimeSpan.FromSeconds(30), "The condition wasn't met in 30 seconds.");
            await Task.Delay(TimeSpan.FromMilliseconds(50), TestContext.Current.CancellationToken);
        }
    }

    private MainForm CreateWindow(Action<MainFormOptions>? configure = null)
    {
        return CreateWindow(_fixture.Services, configure);
    }

    private MainForm CreateWindow(IServiceProvider services, Action<MainFormOptions>? configure = null)
    {
        var options = new MainFormOptions();
        options.CreationProperties.UserDataFolder = _fixture.CreateUserDataFolder();
        configure?.Invoke(options);

        // The window gets the host's address and API key from the services, and its options and dialog service from
        // the test.
        return ActivatorUtilities.CreateInstance<MainForm>(services, Options.Create(options), _dialogService);
    }
}
