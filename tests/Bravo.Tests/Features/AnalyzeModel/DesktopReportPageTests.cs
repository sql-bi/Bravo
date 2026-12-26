using System;
using System.Threading.Tasks;
using Bravo.Core;
using Bravo.Core.PowerBI.Desktop;
using Bravo.Core.Startup;
using Bravo.Shell;
using Bravo.Tests.PowerBI.Desktop;
using Bravo.Tests.Shared;
using Bravo.Tests.Shell;
using Bravo.Tests.WebView;
using Bravo.WebView;
using Xunit;

namespace Bravo.Tests.Features.AnalyzeModel;

public sealed class DesktopReportPageTests : IAsyncLifetime
{
    private const string BadgeOfClosedReport = ".analyze-model .orphan.badge";
    private const string SyncButton = ".analyze-model .ctrl-sync";

    private static readonly DesktopInstance s_budget = new(101, 1001, 50001, "Budget");
    private static readonly DesktopInstance s_sales = new(100, 1000, 50000, "Sales");

    private readonly FakeDesktopEngineClient _engineClient = new();
    private readonly FakeDesktopInstanceDiscovery _instanceDiscovery = new(s_sales);
    private MainFormFixture _fixture = null!;

    public async ValueTask InitializeAsync()
    {
        _fixture = await MainFormFixture.StartAsync(
            instanceDiscovery: _instanceDiscovery,
            engineClient: _engineClient);
    }

    public ValueTask DisposeAsync()
    {
        return _fixture.DisposeAsync();
    }

    [Fact]
    public Task Open_ShowsModelOfReport() => UIThread.RunAsync(async () =>
    {
        using var window = _fixture.CreateWindow();

        var webView = await OpenSalesAsync(window);

        Assert.False(await webView.HasStateAsync(SyncButton, "hidden"));
        Assert.True(await webView.HasStateAsync(BadgeOfClosedReport, "hidden"));
    });

    [Fact]
    public Task Open_OffersRetryAfterFailure() => UIThread.RunAsync(async () =>
    {
        _engineClient.DaxModel = CreateReadError();
        using var window = _fixture.CreateWindow();
        var webView = await window.ShowHomePageAsync();

        await webView.OpenReportAsync("Sales");
        var text = await webView.ReadTextAsync(".error-scene");
        _engineClient.DaxModel = SampleDaxModel.Create();
        await webView.ClickAsync(".error-scene .retry-call");

        await WaitForColumnCountAsync(webView, 2);
        Assert.Contains("Bravo couldn't read the report's model.", text);
        Assert.Contains("The cause of the failure.", text);
    });

    [Fact]
    public Task Sync_ShowsChangedModel() => UIThread.RunAsync(async () =>
    {
        using var window = _fixture.CreateWindow();
        var webView = await OpenSalesAsync(window);
        var changedModel = SampleDaxModel.Create();
        changedModel.Tables[0].Columns.RemoveAt(1);
        _engineClient.DaxModel = changedModel;

        await webView.ClickAsync(SyncButton);

        await WaitForColumnCountAsync(webView, 1);
    });

    [Fact]
    public Task Sync_KeepsModelAfterFailure() => UIThread.RunAsync(async () =>
    {
        using var window = _fixture.CreateWindow();
        var webView = await OpenSalesAsync(window);
        _engineClient.DaxModel = CreateReadError();

        await webView.ClickAsync(SyncButton);

        Assert.Contains("Bravo couldn't read the report's model.", await webView.ReadTextAsync("#dialog-error"));
        await WaitForColumnCountAsync(webView, 2);
        Assert.False(await webView.HasStateAsync(SyncButton, "hidden"));
    });

    [Fact]
    public Task Sync_MarksClosedReport() => UIThread.RunAsync(async () =>
    {
        using var window = _fixture.CreateWindow();
        var webView = await OpenSalesAsync(window);
        _instanceDiscovery.Instances = [];

        await webView.ClickAsync(SyncButton);

        Assert.Contains("The report was closed in Power BI Desktop.", await webView.ReadTextAsync("#dialog-error"));
        await WaitForClosedReportAsync(webView);
        await WaitForColumnCountAsync(webView, 2);
    });

    [Fact]
    public Task Poll_MarksClosedReport() => UIThread.RunAsync(async () =>
    {
        using var window = _fixture.CreateWindow();
        var webView = await OpenSalesAsync(window);

        _instanceDiscovery.Instances = [];
        await PollAsync(webView);

        await WaitForClosedReportAsync(webView);
        await WaitForColumnCountAsync(webView, 2);
    });

    [Fact]
    public Task Poll_KeepsReportOpenAfterFailure() => UIThread.RunAsync(async () =>
    {
        await using var fixture = await MainFormFixture.StartAsync(
            instanceDiscovery: _instanceDiscovery,
            engineClient: _engineClient,
            arguments: new CommandLineArguments(s_sales.Server, "Sales"));
        using var window = fixture.CreateWindow();
        // Unlike a report opened from the connect dialog, a startup report opens before the page requests the list.
        var webView = await window.ShowHomePageAsync();
        await WaitForColumnCountAsync(webView, 2);

        await webView.ExecuteScriptAsync(
            "window.fetch = () => { window.hasFailed = true; return Promise.reject(new Error()); }");
        await PollAsync(webView);
        await webView.WaitUntilAsync("window.hasFailed === true");

        Assert.True(await webView.HasStateAsync(BadgeOfClosedReport, "hidden"));
        Assert.False(await webView.HasStateAsync(SyncButton, "hidden"));
    });

    [Theory]
    [InlineData("Sales")]
    [InlineData("Untitled - Power BI Desktop")] // Never saved, so now it looks like a report that is loading
    public Task Poll_KeepsBusyReportOpen(string windowTitle) => UIThread.RunAsync(async () =>
    {
        using var window = _fixture.CreateWindow();
        var webView = await OpenSalesAsync(window);

        _instanceDiscovery.Instances = [new DesktopInstance(100, 1000, 50000, windowTitle), s_budget];
        _engineClient.HasModel = false;
        await PollAsync(webView);
        // The dialog lists only the other report, because the busy one is already open.
        await webView.WaitForReportsAsync("Budget");

        Assert.True(await webView.HasStateAsync(BadgeOfClosedReport, "hidden"));
        Assert.False(await webView.HasStateAsync(SyncButton, "hidden"));
    });

    [Fact]
    public Task Poll_ShowsNewNameOfReport() => UIThread.RunAsync(async () =>
    {
        using var window = _fixture.CreateWindow();
        var webView = await OpenSalesAsync(window);

        _instanceDiscovery.Instances = [s_sales with { WindowTitle = "Sales 2027" }];
        await PollAsync(webView);

        await webView.WaitUntilAsync("document.querySelector('.chrome-tabs').innerText.includes('Sales 2027')");
        Assert.True(await webView.HasStateAsync(BadgeOfClosedReport, "hidden"));
    });

    [Fact]
    public Task Poll_MarksReportWhosePortWasReused() => UIThread.RunAsync(async () =>
    {
        using var window = _fixture.CreateWindow();
        var webView = await OpenSalesAsync(window);

        _instanceDiscovery.Instances = [new DesktopInstance(200, 2000, 50000, "Another report")];
        await PollAsync(webView);

        await WaitForClosedReportAsync(webView);
    });

    [Fact]
    public Task CloseTab_StopsReading() => UIThread.RunAsync(async () =>
    {
        _engineClient.FrozenInstances = [s_sales];
        using var window = _fixture.CreateWindow();
        var webView = await window.ShowHomePageAsync();
        await webView.OpenReportAsync("Sales");
        await _engineClient.ExtractionStarted.WithTimeout();

        await webView.ClickAsync(".chrome-tab-close");

        await _engineClient.ExtractionCanceled.WithTimeout();
        Assert.Equal("null", await webView.ExecuteScriptAsync("document.querySelector('.error-scene')"));
    });

    [Fact]
    public Task CloseWindow_StopsReading() => UIThread.RunAsync(async () =>
    {
        _engineClient.FrozenInstances = [s_sales];
        using var window = _fixture.CreateWindow();
        var webView = await window.ShowHomePageAsync();
        await webView.OpenReportAsync("Sales");
        await _engineClient.ExtractionStarted.WithTimeout();

        window.Close();

        await _engineClient.ExtractionCanceled.WithTimeout();
    });

    private static Error CreateReadError()
    {
        return DesktopReportErrors.ReadFailed(new InvalidOperationException("The cause of the failure."));
    }

    private static async Task<WebViewControl> OpenSalesAsync(MainForm window)
    {
        var webView = await window.ShowHomePageAsync();
        await webView.OpenReportAsync("Sales");
        await WaitForColumnCountAsync(webView, 2);

        return webView;
    }

    /// <summary>
    /// Makes the page ask for the open reports now, as it does every 10 seconds, by opening the connect dialog.
    /// </summary>
    private static Task PollAsync(WebViewControl webView)
    {
        return webView.ClickAsync(".chrome-tabs-add");
    }

    private static async Task WaitForClosedReportAsync(WebViewControl webView)
    {
        await webView.WaitUntilAsync($"!document.querySelector('{BadgeOfClosedReport}').hidden");

        Assert.True(await webView.HasStateAsync(SyncButton, "hidden"));
    }

    private static Task WaitForColumnCountAsync(WebViewControl webView, int count)
    {
        return webView.WaitUntilAsync(
            $"document.querySelectorAll('.analyze-model .tabulator-table .tabulator-row').length === {count}");
    }
}
