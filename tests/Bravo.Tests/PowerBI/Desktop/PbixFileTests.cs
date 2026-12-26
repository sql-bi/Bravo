using System;
using System.Diagnostics;
using System.Threading.Tasks;
using Bravo.Core;
using Bravo.Core.PowerBI.Desktop;
using Bravo.Tests.Shared;
using Bravo.Tests.Shell;
using Bravo.Tests.WebView;
using Bravo.WebView;
using Xunit;

namespace Bravo.Tests.PowerBI.Desktop;

public sealed class PbixFileTests
{
    private const string Notice = "#dialog-connect .observing";

    private static readonly DesktopInstance s_blank = new(100, 1000, 50000, "Untitled - Power BI Desktop");
    private static readonly DesktopInstance s_sales = new(100, 1000, 50000, "Sales");

    private readonly FakeDesktopEngineClient _engineClient = new();
    private readonly FakeFilePicker _filePicker = new();
    private readonly FakeDesktopInstanceDiscovery _instanceDiscovery = new();

    [Fact]
    public Task Browse_OpensReportOnceLoaded() => RunAsync(async webView =>
    {
        await webView.ClickAsync(".browse-reports");
        await _filePicker.Opened.WithTimeout();
        Assert.False(await webView.ExistsAsync(Notice));

        _instanceDiscovery.Instances = [s_blank];
        _filePicker.Close("Sales.pbix");
        Assert.Contains("Waiting for file opening", await webView.ReadTextAsync(Notice));
        Assert.False(await webView.ExistsAsync(".chrome-tab"));

        _instanceDiscovery.Instances = [s_sales];
        await webView.WaitUntilAsync("document.querySelector('.analyze-model .tabulator-row') !== null");
        Assert.Equal("Sales", await webView.ReadTextAsync(".chrome-tab"));
        await webView.WaitUntilAsync("document.querySelector('#dialog-connect') === null");
        Assert.False(await webView.ExistsAsync("#dialog-error"));
    });

    [Fact]
    public Task Browse_ChangesNothingWhenUserCancelsDialog() => RunAsync(async webView =>
    {
        await webView.ClickAsync(".browse-reports");
        _filePicker.Close(null);
        await Task.Delay(TimeSpan.FromSeconds(1), TestContext.Current.CancellationToken);

        Assert.True(await webView.ExistsAsync("#dialog-connect"));
        Assert.False(await webView.ExistsAsync(Notice));
        Assert.False(await webView.ExistsAsync("#dialog-error"));
    });

    [Fact]
    public Task Browse_OpensOneDialogForDoubleClick() => RunAsync(async webView =>
    {
        await webView.ClickAsync(".browse-reports");
        await webView.ClickAsync(".browse-reports");
        await _filePicker.Opened.WithTimeout();
        await Task.Delay(TimeSpan.FromSeconds(1), TestContext.Current.CancellationToken);

        Assert.Equal(1, _filePicker.Count);
    });

    [Theory]
    [InlineData(".cancel-observing")]
    [InlineData("#dialog-connect .button[data-action=cancel]")]
    [InlineData("#dialog-connect .ctrl-close")]
    public Task Cancel_KeepsReportFromOpeningLater(string button) => RunAsync(async webView =>
    {
        await OpenFileAsync(webView);

        await webView.ClickAsync(button);
        await webView.WaitUntilAsync($"document.querySelector('{Notice}') === null");
        _instanceDiscovery.Instances = [s_sales];
        // Longer than the interval between two checks for the report.
        await Task.Delay(TimeSpan.FromSeconds(2), TestContext.Current.CancellationToken);

        Assert.False(await webView.ExistsAsync(".chrome-tab"));
        Assert.False(await webView.ExistsAsync("#dialog-error"));
    });

    [Fact]
    public Task Cancel_IgnoresFilePickedLater() => RunAsync(async webView =>
    {
        await webView.ClickAsync(".browse-reports");
        await _filePicker.Opened.WithTimeout();

        await webView.ClickAsync("#dialog-connect .button[data-action=cancel]");
        await webView.WaitUntilAsync("document.querySelector('#dialog-connect') === null");
        _instanceDiscovery.Instances = [s_sales];
        _filePicker.Close("Sales.pbix");
        await Task.Delay(TimeSpan.FromSeconds(1), TestContext.Current.CancellationToken);

        Assert.False(await webView.ExistsAsync(".chrome-tab"));
        Assert.False(await webView.ExistsAsync("#dialog-error"));
    });

    [Fact]
    public async Task CloseWindow_StopsWaiting()
    {
        var stopwatch = new Stopwatch();

        await RunAsync(async webView =>
        {
            await OpenFileAsync(webView);
            stopwatch.Start();
            // The host stops when the test ends, and would wait up to 30 seconds for a request that is still pending.
            webView.FindForm()!.Close();
        });

        Assert.True(stopwatch.Elapsed < TimeSpan.FromSeconds(10), $"It took {stopwatch.Elapsed}.");
    }

    [Fact]
    public Task Browse_RemovesNoticeWhenPowerBIDesktopCloses() => RunAsync(async webView =>
    {
        await OpenFileAsync(webView);

        _instanceDiscovery.Instances = [];

        await webView.WaitUntilAsync($"document.querySelector('{Notice}') === null");
        Assert.True(await webView.ExistsAsync("#dialog-connect"));
        Assert.False(await webView.ExistsAsync("#dialog-error"));
    });

    [Fact]
    public Task Browse_KeepsWaitingInOtherSection() => RunAsync(async webView =>
    {
        await OpenFileAsync(webView);

        await webView.ClickAsync("#item-open-vpax");
        _instanceDiscovery.Instances = [s_sales];

        Assert.Equal("Sales", await webView.ReadTextAsync(".chrome-tab"));
    });

    [Theory]
    [InlineData("live-connection", "This report uses a live connection")]
    [InlineData("read-failed", "Bravo couldn't read the report's model.")]
    public Task Browse_ShowsProblemOfModelInTab(string code, string message) => RunAsync(async webView =>
    {
        _engineClient.DaxModel = new Error($"power-bi/desktop/{code}", "Message");
        await OpenFileAsync(webView);

        _instanceDiscovery.Instances = [new DesktopInstance(100, 1000, 50000, "Sales [Read-Only] - Power BI Desktop")];

        Assert.Contains(message, await webView.ReadTextAsync(".error-scene"));
        Assert.Equal("Sales [Read-Only]", await webView.ReadTextAsync(".chrome-tab"));
    });

    [Fact]
    public Task Drop_IgnoresPbixFile() => RunAsync(async webView =>
    {
        await webView.ExecuteScriptAsync(
            "const data = new DataTransfer(); data.items.add(new File(['content'], 'Sales.pbix')); "
                + "window.dispatchEvent(new DragEvent('drop', { dataTransfer: data, cancelable: true }));");
        await Task.Delay(TimeSpan.FromSeconds(1), TestContext.Current.CancellationToken);

        Assert.False(await webView.ExistsAsync(".chrome-tab"));
        Assert.False(await webView.ExistsAsync("#dialog-error"));
    });

    [Theory]
    [InlineData("not-installed", "No app is set up to open PBIX files.")]
    [InlineData("open-failed", "Windows couldn't open the file.")]
    [InlineData("open-timed-out", "When the report is open, select it from the list.")]
    public Task Browse_ShowsProblem(string code, string message)
    {
        var error = new Error($"power-bi/desktop/{code}", "Message");

        return RunAsync(error, async webView =>
        {
            _filePicker.Close("Sales.pbix");
            await webView.ClickAsync(".browse-reports");

            Assert.Contains(message, await webView.ReadTextAsync("#dialog-error"));
            Assert.False(await webView.ExistsAsync(Notice));
            Assert.True(await webView.ExistsAsync("#dialog-connect"));
        });
    }

    /// <summary>
    /// Picks a file and leaves Power BI Desktop loading it.
    /// </summary>
    private async Task OpenFileAsync(WebViewControl webView)
    {
        _instanceDiscovery.Instances = [s_blank];
        _filePicker.Close("Sales.pbix");
        await webView.ClickAsync(".browse-reports");
        await webView.WaitUntilAsync($"document.querySelector('{Notice}') !== null");
        // Give the host time to see Power BI Desktop running.
        await Task.Delay(TimeSpan.FromMilliseconds(500), TestContext.Current.CancellationToken);
    }

    private Task RunAsync(Func<WebViewControl, Task> test)
    {
        return RunAsync(new DesktopLaunch(ProcessId: 100), test);
    }

    private Task RunAsync(
        Result<DesktopLaunch> launch,
        Func<WebViewControl, Task> test) => UIThread.RunAsync(async () =>
    {
        await using var fixture = await MainFormFixture.StartAsync(
            instanceDiscovery: _instanceDiscovery,
            engineClient: _engineClient,
            filePicker: _filePicker,
            launcher: new FakeDesktopLauncher(launch));
        using var window = fixture.CreateWindow();
        var webView = await window.ShowHomePageAsync();
        await webView.ClickAsync(".quick-attach-pbi");

        await test(webView);
    });
}
