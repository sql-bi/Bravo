using System.IO;
using System.Threading.Tasks;
using Bravo.Core;
using Bravo.Core.PowerBI.Desktop;
using Bravo.Core.Startup;
using Bravo.Tests.PowerBI.Desktop;
using Bravo.Tests.Shared;
using Bravo.Tests.Shell;
using Bravo.Tests.WebView;
using Bravo.WebView;
using Xunit;

namespace Bravo.Tests.Startup;

public sealed class StartupReportTests
{
    private static readonly DesktopInstance s_sales = new(100, 1000, 50000, "Sales");
    private static readonly DesktopInstance s_budget = new(200, 2000, 50002, "Budget");
    private static readonly DesktopInstance s_stock = new(300, 3000, 50003, "Stock");

    private readonly FakeDesktopEngineClient _engineClient = new();
    private readonly FakeDesktopInstanceDiscovery _instanceDiscovery = new(s_sales);

    [Fact]
    public Task Show_OpensStartupReport() => UIThread.RunAsync(async () =>
    {
        await using var fixture = await StartAsync("localhost:50000");
        using var window = fixture.CreateWindow();

        var webView = await window.ShowHomePageAsync();

        await WaitForModelAsync(webView);
        Assert.Equal("Sales", await webView.ReadTextAsync(".chrome-tab"));
    });

    [Fact]
    public Task Show_OffersRetryWhileStartupReportLoads() => UIThread.RunAsync(async () =>
    {
        _instanceDiscovery.Instances = [new DesktopInstance(100, 1000, 50000, "Untitled - Power BI Desktop")];
        _engineClient.HasModel = false;
        _engineClient.DaxModel = DesktopReportErrors.NotReady;
        await using var fixture = await StartAsync("localhost:50000");
        using var window = fixture.CreateWindow();

        var webView = await window.ShowHomePageAsync();
        var text = await webView.ReadTextAsync(".error-scene");
        _engineClient.DaxModel = SampleDaxModel.Create();
        await webView.ClickAsync(".error-scene .retry-call");

        await WaitForModelAsync(webView);
        Assert.Contains("is not yet ready", text);
    });

    [Theory]
    [InlineData("localhost:50001", "The report was closed in Power BI Desktop.")]
    [InlineData("<b>SERVER</b>", "This report uses a live connection")]
    public Task Show_ExplainsWhyStartupReportCannotOpen(string server, string message) => UIThread.RunAsync(async () =>
    {
        await using var fixture = await StartAsync(server);
        using var window = fixture.CreateWindow();

        var webView = await window.ShowHomePageAsync();
        var text = await webView.ReadTextAsync("#dialog-error");
        var tab = await webView.ExecuteScriptAsync("document.querySelector('.chrome-tab')");
        await webView.ClickAsync("#dialog-error .button");
        await webView.OpenReportAsync("Sales");

        await WaitForModelAsync(webView);
        Assert.Contains(message, text);
        Assert.DoesNotContain("SERVER", text);
        Assert.Equal("null", tab);
    });

    [Fact]
    public Task Show_OpensStartupReportDespiteInvalidArgument() => UIThread.RunAsync(async () =>
    {
        // The message quotes the invalid argument, which can contain markup.
        var error = StartupErrors.InvalidArguments(["Unrecognized command or argument '<b>other</b>'."]);
        await using var fixture = await StartAsync("localhost:50000", error);
        using var window = fixture.CreateWindow();

        var webView = await window.ShowHomePageAsync();

        await WaitForModelAsync(webView);
        var text = await webView.ReadTextAsync("#dialog-error");
        Assert.Contains("Bravo was started with invalid arguments.", text);
        Assert.Contains("Unrecognized command or argument '<b>other</b>'.", text);
    });

    [Fact]
    public Task Show_ReportsSettingsErrorFirst() => UIThread.RunAsync(async () =>
    {
        await using var fixture = await StartAsync("localhost:50001");
        File.WriteAllText(fixture.SettingsPath, "This isn't JSON.");
        using var window = fixture.CreateWindow();

        var webView = await window.ShowHomePageAsync();
        var text = await webView.ReadTextAsync("#dialog-error");
        var dialogCount = await webView.ExecuteScriptAsync("document.querySelectorAll('#dialog-error').length");
        await webView.ClickAsync("#dialog-error .button");

        await webView.WaitUntilAsync(
            "[...document.querySelectorAll('#dialog-error')].some(dialog => dialog.innerText.includes('was closed'))");
        Assert.Contains("usersettings.backup.json", text);
        Assert.Equal("1", dialogCount);
    });

    [Fact]
    public Task Start_OpensEveryReportInOrder() => UIThread.RunAsync(async () =>
    {
        _instanceDiscovery.Instances = [s_sales, s_budget, s_stock];
        await using var fixture = await StartAsync(s_sales.Server);
        fixture.Start(new CommandLineArguments(s_budget.Server, "Budget"));
        using var window = fixture.CreateWindow();
        var webView = await window.ShowHomePageAsync();
        await WaitForTabsAsync(webView, "Sales|Budget", current: "Budget");

        fixture.Start(new CommandLineArguments(s_stock.Server, "Stock"));
        await WaitForTabsAsync(webView, "Sales|Budget|Stock", current: "Stock");

        fixture.Start(new CommandLineArguments(s_sales.Server, "Sales"));
        await WaitForTabsAsync(webView, "Sales|Budget|Stock", current: "Sales");
    });

    [Fact]
    public Task Start_KeepsDialogOpen() => UIThread.RunAsync(async () =>
    {
        await using var fixture = await StartAsync(CommandLineArguments.None);
        using var window = fixture.CreateWindow();
        var webView = await window.ShowHomePageAsync();
        await webView.ClickAsync(".quick-attach-pbi");
        await webView.WaitForReportsAsync("Sales");

        fixture.Start(new CommandLineArguments(s_sales.Server, "Sales"));

        await WaitForModelAsync(webView);
        Assert.Equal("true", await webView.ExecuteScriptAsync("document.querySelector('#dialog-connect') !== null"));
    });

    [Fact]
    public Task Start_ChangesNothingWithoutArguments() => UIThread.RunAsync(async () =>
    {
        await using var fixture = await StartAsync(s_sales.Server);
        using var window = fixture.CreateWindow();
        var webView = await window.ShowHomePageAsync();
        await WaitForModelAsync(webView);

        fixture.Start(CommandLineArguments.None);
        // The page handles one start at a time, so once this report is open, it has handled the previous start too.
        _instanceDiscovery.Instances = [s_sales, s_budget];
        fixture.Start(new CommandLineArguments(s_budget.Server, "Budget"));

        await WaitForTabsAsync(webView, "Sales|Budget", current: "Budget");
        Assert.Equal("null", await webView.ExecuteScriptAsync("document.querySelector('#dialog-error')"));
    });

    [Fact]
    public Task Start_ShowsEveryError() => UIThread.RunAsync(async () =>
    {
        const string Errors = "[...document.querySelectorAll('#dialog-error')].map(dialog => dialog.innerText).join()";
        await using var fixture = await StartAsync(s_sales.Server);
        using var window = fixture.CreateWindow();
        var webView = await window.ShowHomePageAsync();
        await WaitForModelAsync(webView);

        fixture.Start(CommandLineArguments.Parse(["--other"]));
        await webView.WaitUntilAsync($"{Errors}.includes('--other')");
        fixture.Start(new CommandLineArguments("powerbi://api.powerbi.com", "Sales"));
        await webView.WaitUntilAsync($"{Errors}.includes('This report uses a live connection')");

        await WaitForTabsAsync(webView, "Sales", current: "Sales");
    });

    [Fact]
    public Task Reload_OpensOnlyLaterReports() => UIThread.RunAsync(async () =>
    {
        _instanceDiscovery.Instances = [s_sales, s_budget];
        await using var fixture = await StartAsync(s_sales.Server);
        using var window = fixture.CreateWindow();
        var webView = await window.ShowHomePageAsync();
        await WaitForModelAsync(webView);

        await webView.NavigateAsync(webView.Reload);
        await webView.WaitUntilAsync("document.querySelector('.welcome') !== null");
        fixture.Start(new CommandLineArguments(s_budget.Server, "Budget"));

        await WaitForTabsAsync(webView, "Budget", current: "Budget");
    });

    /// <summary>
    /// The first model to load selects a page in the sidebar. Here, that model loads while another tab is current.
    /// </summary>
    [Fact]
    public Task ChangeTab_ShowsReportThatLoadedInBackground() => UIThread.RunAsync(async () =>
    {
        _instanceDiscovery.Instances = [s_sales, s_budget];
        _engineClient.FrozenInstances = [s_sales, s_budget];
        await using var fixture = await StartAsync(s_sales.Server);
        fixture.Start(new CommandLineArguments(s_budget.Server, "Budget"));
        using var window = fixture.CreateWindow();
        var webView = await window.ShowHomePageAsync();
        await webView.WaitUntilAsync("document.querySelectorAll('.sheet.loading').length === 2");
        _engineClient.FrozenInstances = [s_budget];
        await webView.WaitUntilAsync("document.querySelectorAll('.sheet.loading').length === 1");

        // This goes back to the first tab.
        fixture.Start(new CommandLineArguments(s_sales.Server, "Sales"));
        await WaitForTabsAsync(webView, "Sales|Budget", current: "Sales");

        await webView.WaitUntilAsync(
            "document.querySelector('.analyze-model .tabulator-table .tabulator-row')?.getClientRects().length > 0");
    });

    private Task<MainFormFixture> StartAsync(string server, Error? error = null)
    {
        return StartAsync(new CommandLineArguments(server, "Sales", error));
    }

    private Task<MainFormFixture> StartAsync(CommandLineArguments arguments)
    {
        return MainFormFixture.StartAsync(
            instanceDiscovery: _instanceDiscovery,
            engineClient: _engineClient,
            arguments: arguments);
    }

    private static Task WaitForModelAsync(WebViewControl webView)
    {
        return webView.WaitUntilAsync(
            "document.querySelectorAll('.analyze-model .tabulator-table .tabulator-row').length === 2");
    }

    private static Task WaitForTabsAsync(WebViewControl webView, string names, string current)
    {
        return webView.WaitUntilAsync(
            $"[...document.querySelectorAll('.chrome-tab')].map(tab => tab.innerText.trim()).join('|') === '{names}'"
                + $" && document.querySelector('.chrome-tab[active]')?.innerText.trim() === '{current}'");
    }
}
