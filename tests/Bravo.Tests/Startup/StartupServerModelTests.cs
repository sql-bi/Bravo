using System;
using System.Threading.Tasks;
using Bravo.Core.AnalysisServices;
using Bravo.Core.Startup;
using Bravo.Tests.Features.FormatDax;
using Bravo.Tests.Shared;
using Bravo.Tests.Shell;
using Bravo.Tests.WebView;
using Bravo.WebView;
using Xunit;
using static Bravo.Tests.Features.FormatDax.FormatDaxPageExtensions;
using static Bravo.Tests.Shell.SceneExtensions;

namespace Bravo.Tests.Startup;

/// <summary>
/// Tests the reports with a live connection to an Analysis Services server.
/// </summary>
public sealed class StartupServerModelTests : IAsyncLifetime
{
    private const string Server = @"SERVER\TABULAR";

    private readonly FakeAnalysisServicesEngineClient _engineClient = new();
    private MainFormFixture _fixture = null!;

    public async ValueTask InitializeAsync()
    {
        _fixture = await MainFormFixture.StartAsync(analysisServicesEngineClient: _engineClient);
    }

    public ValueTask DisposeAsync()
    {
        return _fixture.DisposeAsync();
    }

    [Fact]
    public Task Start_OpensModelWithNameOfReport() => _fixture.RunOnHomePageAsync(async webView =>
    {
        const string Name = "R&D <b class='injected'>Report</b>";

        Start(Server, Name);

        await webView.WaitForModelAsync();
        Assert.Equal(Name, await webView.EvaluateAsync("document.querySelector('.chrome-tab-title').textContent"));
        Assert.False(await webView.ExistsAsync(".injected"));
        Assert.False(await webView.ExistsAsync("#dialog-power-bi-signin"));
        await webView.ClickAsync("#item-ManageDates");
        Assert.Contains(
            "This feature is supported only by models in Power BI Desktop mode.",
            await webView.ReadTextAsync(".unsupported-scene"));
    });

    [Fact]
    public Task Start_GoesToOpenModel() => _fixture.RunOnHomePageAsync(async webView =>
    {
        Start(Server, "Report");
        await webView.WaitForTabsAsync("Report");
        Start("other", "Other report");
        await webView.WaitForTabsAsync("Report|Other report", current: "Other report");

        // Another report on the same model.
        Start(Server.ToLowerInvariant(), "Third report");

        await webView.WaitForTabsAsync("Third report|Other report", current: "Third report");
    });

    [Fact]
    public Task Start_OffersRetryAfterFailure() => _fixture.RunOnHomePageAsync(async webView =>
    {
        _engineClient.Content = AnalysisServicesErrors.ConnectionFailed(new InvalidOperationException("The cause."));

        Start(Server, "Report");
        var text = await webView.ReadTextAsync(ErrorPage);
        _engineClient.Content = null;
        await webView.ClickAsync($"{ErrorPage} .retry-call");

        await webView.WaitForModelAsync();
        Assert.Contains("Bravo cannot connect to the Analysis Services server.", text);
        Assert.Contains("The cause.", text);
    });

    [Fact]
    public Task Start_OpensExportDataForUserWhoCanOnlyQuery() => _fixture.RunOnHomePageAsync(async webView =>
    {
        _engineClient.Content = FakeAnalysisServicesEngineClient.CreateTablesOnlyContent();

        Start(Server, "Report");

        await webView.WaitForElementAsync(".export-data .tabulator-row");
        await webView.ClickAsync("#item-AnalyzeModel");
        Assert.Contains(
            "This feature requires administrator permission on the database, which your account does not have.",
            await webView.ReadTextAsync(".unsupported-scene"));
    });

    [Fact]
    public Task Sync_KeepsModelAfterFailure() => _fixture.RunOnHomePageAsync(async webView =>
    {
        Start(Server, "Report");
        await webView.WaitForModelAsync();
        _engineClient.Content = AnalysisServicesErrors.ConnectionFailed(new InvalidOperationException("The cause."));

        await webView.ClickAsync(".analyze-model .ctrl-sync:not([disabled])");

        Assert.Contains("The cause.", await webView.ReadTextAsync("#dialog-error"));
        await webView.WaitForModelAsync();
    });

    [Fact]
    public Task FormatSelected_ChangesModelWithoutAsking() => _fixture.RunOnHomePageAsync(async webView =>
    {
        Start(Server, "Report");
        await webView.WaitForModelAsync();
        await webView.OpenFormatDaxAsync(ReportMeasures);

        await webView.ClickCheckboxAsync("Total Amount");
        await webView.WaitForSelectionAsync(1);
        await webView.ClickAsync(FormatSelected);

        await webView.WaitForElementAsync(SuccessPage);
        Assert.Equal("\nSUM ( Sales[Amount] )", _engineClient.Measures["Total Amount"].Expression);
    });

    private void Start(string server, string reportName)
    {
        _fixture.Start(new CommandLineArguments(server, "Sales"), reportName);
    }
}
