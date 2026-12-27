using System;
using System.IO;
using System.Linq;
using System.Net.Http;
using System.Threading.Tasks;
using Bravo.Core.PowerBI.Desktop;
using Bravo.Tests.PowerBI.Desktop;
using Bravo.Tests.Shared;
using Bravo.Tests.Shell;
using Bravo.Tests.WebView;
using Bravo.WebView;
using Dax.Formatter.Models;
using Dax.Metadata;
using Xunit;
using static Bravo.Tests.Features.FormatDax.FormatDaxPageExtensions;

namespace Bravo.Tests.Features.FormatDax;

public sealed class FormatDaxPageTests : IAsyncLifetime
{
    private const string AllMeasures = "Average Amount|Total Amount|YTD Amount";
    private const string ErrorDialog = "#dialog-error";
    private const string ReportMeasures = "Average Amount|Total Amount";

    private static readonly string[] s_reportExpressions = ["SUM(Sales[Amount])", "AVERAGE ( Sales[Amount] )"];
    private static readonly DesktopInstance s_sales = new(100, 1000, 50000, "Sales");

    private readonly FakeBrowserLauncher _browserLauncher = new();
    private readonly FakeDaxFormatterClient _daxFormatterClient = new();
    private readonly FakeDesktopEngineClient _engineClient = new();
    private readonly FakeDesktopInstanceDiscovery _instanceDiscovery = new(s_sales);
    private MainFormFixture _fixture = null!;

    public async ValueTask InitializeAsync()
    {
        _fixture = await MainFormFixture.StartAsync(
            instanceDiscovery: _instanceDiscovery,
            engineClient: _engineClient,
            daxFormatterClient: _daxFormatterClient,
            browserLauncher: _browserLauncher);
    }

    public ValueTask DisposeAsync()
    {
        return _fixture.DisposeAsync();
    }

    [Fact]
    public Task Open_ListsMeasuresOfReportAndSendsNothing() => RunAsync(async webView =>
    {
        // YTD Amount isn't in the list, because Manage Dates created it.
        await OpenReportAsync(webView);

        await webView.WaitForSummaryAsync(
            "Your dataset contains 2 measures: 0 with errors, 0 to format, 2 to analyze (analyze now).");
        Assert.True(await webView.ExistsAsync($"{Page} .tabulator-row.row-hidden"));
        // Until Bravo can write to a report, the page looks as it does for a model that can't be changed.
        Assert.False(await webView.HasStateAsync($"{Page} .readonly.badge", "hidden"));
        Assert.False(await webView.HasStateAsync(SyncButton, "hidden"));
        Assert.False(await webView.ExistsAsync($"{Page} .column-select"));
        Assert.Equal("Format Selected", await webView.ReadTextAsync($"{Page} .do-format"));
        Assert.True(await webView.ExistsAsync($"{Page} .do-format[disabled]"));
        await AssertNothingElseIsSentAsync(0);
    });

    [Fact]
    public Task Open_ListsMeasuresOfVpaxFileAndSendsNothing() => RunAsync(async webView =>
    {
        await webView.DropFileAsync(SampleVpaxFile.Create(), "Sales.vpax");
        await webView.WaitForModelAsync();

        // A VPAX file doesn't say that Manage Dates created YTD Amount.
        await webView.OpenFormatDaxAsync(AllMeasures);

        Assert.True(await webView.ExistsAsync($"{Page} .tabulator-row.row-hidden"));
        Assert.False(await webView.HasStateAsync($"{Page} .readonly.badge", "hidden"));
        Assert.True(await webView.HasStateAsync(SyncButton, "hidden"));
        Assert.Equal("Format (Unsupported)", await webView.ReadTextAsync($"{Page} .do-format"));
        await AssertNothingElseIsSentAsync(0);
    });

    [Fact]
    public Task Open_ShowsModelWithoutMeasures() => RunAsync(async webView =>
    {
        var daxModel = SampleDaxModel.Create();
        daxModel.Tables[0].Measures.Clear();
        _engineClient.DaxModel = daxModel;

        await OpenReportAsync(webView, "");

        await webView.WaitForSummaryAsync("Your dataset contains 0 measures: 0 with errors and 0 to format.");
        Assert.False(await webView.ExistsAsync(ErrorDialog));
    });

    [Fact]
    public Task Preview_SendsOnlyOpenMeasure() => RunAsync(async webView =>
    {
        await OpenReportAsync(webView);

        await webView.ClickMeasureAsync("Total Amount");
        await webView.WaitForCodeAsync("current", "SUM(Sales[Amount])");
        await webView.ClickAsync("#item-formatted");
        Assert.Contains(
            "To generate a preview, Bravo needs to send this measure to the DAX Formatter service.",
            await webView.ReadTextAsync(PreviewArea));
        await webView.ClickAsync(Preview);

        await webView.WaitForCodeAsync("formatted", "SUM ( Sales[Amount] )");
        Assert.True(await webView.HasStateAsync(PreviewArea, "hidden"));
        await webView.WaitForStatusAsync("Total Amount", "icon-unformatted");
        await webView.WaitForStatusAsync("Average Amount", "");
        await webView.WaitForSummaryAsync(
            "Your dataset contains 2 measures: 0 with errors, 1 to format, 1 to analyze (analyze now).");
        Assert.Equal([["SUM(Sales[Amount])"]], _daxFormatterClient.SentExpressions);
    });

    [Fact]
    public Task PreviewAll_SendsEveryListedMeasure() => RunAsync(async webView =>
    {
        await OpenReportAsync(webView);
        await webView.OpenPreviewAsync("Average Amount");

        await webView.ClickAsync(PreviewAll);

        await webView.WaitForStatusAsync("Total Amount", "icon-unformatted");
        await webView.WaitForStatusAsync("Average Amount", "icon-completed");
        await webView.WaitForSummaryAsync("Your dataset contains 2 measures: 0 with errors and 1 to format.");
        Assert.Equal([s_reportExpressions], _daxFormatterClient.SentExpressions);
        Assert.False(await webView.ExistsAsync(ConfirmDialog));

        await webView.ClickAsync("#body-formatted .refresh");

        await WaitForRequestsAsync(2);
        Assert.Equal(s_reportExpressions, _daxFormatterClient.SentExpressions[1]);
    });

    [Fact]
    public Task PreviewAll_ShowsSyntaxErrorInCode() => RunAsync(async webView =>
    {
        SetExpression("Total Amount", "SUM(Sales[Amount])\n*");
        await OpenReportAsync(webView);
        await webView.OpenPreviewAsync("Total Amount");

        await webView.ClickAsync(PreviewAll);

        await webView.WaitForStatusAsync("Total Amount", "icon-alert");
        await webView.WaitForCodeAsync("formatted", "SUM(Sales[Amount])\n*");
        Assert.Contains(
            "syntax error, expression expected",
            await webView.ReadTextAsync("#body-formatted .CodeMirror-error-line"));
        await webView.WaitForSummaryAsync("Your dataset contains 2 measures: 1 with errors and 0 to format.");
    });

    [Theory]
    [InlineData(null)]
    [InlineData("\nAVERAGE ( Sales[Amount] )")]
    [InlineData("AVERAGE ( Sales[Amount] )\r\n")]
    public Task PreviewAll_CountsInvisibleDifferencesAsFormatted(string? expression) => RunAsync(async webView =>
    {
        SetExpression("Average Amount", expression);
        await OpenReportAsync(webView);
        await webView.OpenPreviewAsync("Average Amount");

        await webView.ClickAsync(PreviewAll);

        await webView.WaitForStatusAsync("Average Amount", "icon-completed");
    });

    [Fact]
    public Task AnalyzeNow_AsksBeforeItSends() => RunAsync(async webView =>
    {
        await OpenReportAsync(webView);

        await webView.ClickAsync(AnalyzeNow);
        Assert.Contains(
            "To perform an analysis, Bravo must send all measures to the DAX Formatter service. "
                + "Are you sure to continue?",
            await webView.ReadTextAsync(ConfirmDialog));
        // Canceling doesn't count as an answer for the next time.
        await webView.ClickAsync($"{ConfirmDialog} .remember");
        await CloseConfirmDialogAsync(webView, "cancel");
        await AssertNothingElseIsSentAsync(0);

        await webView.ClickAsync(AnalyzeNow);
        await webView.WaitForElementAsync(ConfirmDialog);
        // A dialog that the user has turned off is there too, but hidden, and it sends the measures at once.
        Assert.False(await webView.HasStateAsync(ConfirmDialog, "hidden"));
        await AssertNothingElseIsSentAsync(0);
        await webView.ClickAsync($"{ConfirmDialog} .remember");
        await CloseConfirmDialogAsync(webView, "ok");
        await WaitForRequestsAsync(1);
        await webView.WaitForSummaryAsync("Your dataset contains 2 measures: 0 with errors and 1 to format.");

        SetExpression("Total Amount", "MAX(Sales[Amount])");
        await webView.ClickAsync(SyncButton);
        await webView.WaitForElementAsync(AnalyzeNow);
        await webView.ClickAsync(AnalyzeNow);
        // The dialog is still there, but the user doesn't see it.
        Assert.True(await webView.HasStateAsync(ConfirmDialog, "hidden"));
        await WaitForRequestsAsync(2);
    });

    [Fact]
    public Task AutomaticPreviewSwitch_SendsOnlyWhenTurnedOn() => RunAsync(async webView =>
    {
        await OpenReportAsync(webView);
        await webView.OpenPreviewAsync("Total Amount");

        await webView.ClickAsync(AutomaticPreviewSwitch);
        await webView.ClickAsync(AutomaticPreviewSwitch);
        await AssertNothingElseIsSentAsync(0);

        await webView.ClickAsync(AutomaticPreviewSwitch);
        await webView.WaitForStatusAsync("Average Amount", "icon-completed");
        await AssertNothingElseIsSentAsync(1);
        Assert.Equal(s_reportExpressions, _daxFormatterClient.SentExpressions[0]);
    });

    [Fact]
    public Task AutomaticPreviewSwitch_BelongsToItsTab() => RunAsync(async webView =>
    {
        await webView.DropFileAsync(SampleVpaxFile.Create(), "First.vpax");
        await webView.WaitForModelAsync();
        await webView.OpenFormatDaxAsync(AllMeasures);
        await webView.OpenPreviewAsync("Total Amount");
        await webView.DropFileAsync(SampleVpaxFile.Create(), "Second.vpax");
        await webView.WaitUntilAsync("document.querySelectorAll('.dax-formatter .tabulator-table').length === 2");
        await webView.ClickMeasureAsync("Total Amount");
        await webView.ClickAsync($"{Page} #item-formatted");

        await webView.ClickAsync($"{Page} label[for]");

        await webView.WaitForStatusAsync("Total Amount", "icon-unformatted");
        await AssertNothingElseIsSentAsync(1);
    });

    [Fact]
    public Task AutomaticPreview_SendsOnlyWhatIsNeeded() => RunAsync(async webView =>
    {
        File.WriteAllText(
            _fixture.SettingsPath,
            """{ "customOptions": { "formatting": { "preview": true } } }""");
        // The page reads the settings when it starts.
        await webView.NavigateAsync(webView.Reload);
        await webView.WaitForElementAsync(".welcome");
        await webView.OpenReportAsync("Sales");
        await webView.WaitForModelAsync();
        await AssertNothingElseIsSentAsync(0);

        await webView.OpenFormatDaxAsync(ReportMeasures);
        await webView.WaitForStatusAsync("Total Amount", "icon-unformatted");
        Assert.Equal([s_reportExpressions], _daxFormatterClient.SentExpressions);

        // Nothing has changed in the measures.
        await webView.ClickAsync(SyncButton);
        await webView.ChangeOptionAsync("daxformatter-linebreakstyle", "'0'");
        await webView.ClickAsync("#item-AnalyzeModel");
        await webView.ClickAsync("#item-DaxFormatter");
        await AssertNothingElseIsSentAsync(1);

        await webView.ChangeOptionAsync("daxformatter-linestyle", "'1'");
        await WaitForRequestsAsync(2);
        await webView.WaitForStatusAsync("Total Amount", "icon-unformatted");

        // On another page, Bravo waits until the user comes back.
        await webView.ClickAsync("#item-AnalyzeModel");
        SetExpression("Total Amount", "MAX(Sales[Amount])");
        await webView.ClickAsync(".analyze-model .ctrl-sync");
        await webView.ChangeOptionAsync("region", "'EU'");
        await AssertNothingElseIsSentAsync(2);
        await webView.ClickAsync("#item-DaxFormatter");
        await WaitForRequestsAsync(3);
        Assert.Equal(["MAX(Sales[Amount])", s_reportExpressions[1]], _daxFormatterClient.SentExpressions[2]);
        Assert.Equal(';', _daxFormatterClient.Requests[2].ListSeparator);
        await webView.WaitForStatusAsync("Total Amount", "icon-unformatted");
        await AssertNothingElseIsSentAsync(3);
    });

    /// <summary>
    /// Checks the names and values that Bravo 1.x writes to the settings file. Don't change them.
    /// </summary>
    [Fact]
    public Task Options_AreReadFromSettingsOfBravo1x() => RunAsync(async webView =>
    {
        const string Settings = """
            {
              "customOptions": {
                "formatting": {
                  "preview": true,
                  "region": "EU",
                  "daxFormatter": {
                    "lineStyle": 1,
                    "spacingStyle": 1,
                    "lineBreakStyle": 1,
                    "includeTimeIntelligence": true
                  }
                }
              }
            }
            """;
        File.WriteAllText(_fixture.SettingsPath, Settings);
        await webView.NavigateAsync(webView.Reload);
        await webView.WaitForElementAsync(".welcome");

        await OpenReportAsync(webView, AllMeasures);

        await WaitForRequestsAsync(1);
        var request = _daxFormatterClient.Requests[0];
        Assert.Equal(3, request.Dax.Count);
        Assert.Equal((';', ','), (request.ListSeparator, request.DecimalSeparator));
        Assert.Equal(DaxFormatterLineStyle.ShortLine, request.MaxLineLength);
        Assert.Equal(DaxFormatterSpacingStyle.NoSpaceAfterFunction, request.SkipSpaceAfterFunctionName);
    });

    [Fact]
    public Task Options_ChooseSeparatorsByFirstMeasure() => RunAsync(async webView =>
    {
        SetExpression("Average Amount", "FORMAT(1,\"0;-0;-\")");
        await OpenReportAsync(webView);
        await webView.OpenPreviewAsync("Average Amount");

        await webView.ClickAsync(Preview);
        await webView.WaitForStatusAsync("Average Amount", "icon-unformatted");
        await webView.OpenPreviewAsync("Total Amount");
        await webView.ClickAsync(PreviewAll);

        // The first measure of the model is Total Amount.
        await WaitForRequestsAsync(2);
        Assert.Equal([';', ','], _daxFormatterClient.Requests.Select(request => request.ListSeparator));
    });

    [Fact]
    public Task Options_ApplyToNextPreview() => RunAsync(async webView =>
    {
        await OpenReportAsync(webView);
        await webView.OpenPreviewAsync("Total Amount");
        await webView.ClickAsync(PreviewAll);
        await webView.WaitForStatusAsync("Total Amount", "icon-unformatted");

        await webView.ChangeOptionAsync("region", "'EU'");
        await webView.ChangeOptionAsync("daxformatter-linestyle", "'1'");
        await webView.ChangeOptionAsync("daxformatter-spacingstyle", "'1'");
        await webView.ChangeOptionAsync("daxformatter-includetimeintelligence", "true");
        await webView.WaitForMeasuresAsync(AllMeasures);
        // Without automatic preview, the old previews stay until the user asks for new ones.
        await AssertNothingElseIsSentAsync(1);
        await webView.WaitForStatusAsync("Total Amount", "icon-unformatted");
        await webView.WaitForStatusAsync("YTD Amount", "");
        await webView.OpenPreviewAsync("YTD Amount");
        await webView.ClickAsync(PreviewAll);

        await webView.WaitForStatusAsync("YTD Amount", "icon-unformatted");
        var (first, second) = (_daxFormatterClient.Requests[0], _daxFormatterClient.Requests[1]);
        Assert.Equal((',', '.'), (first.ListSeparator, first.DecimalSeparator));
        Assert.Equal((';', ','), (second.ListSeparator, second.DecimalSeparator));
        Assert.Equal(DaxFormatterLineStyle.LongLine, first.MaxLineLength);
        Assert.Equal(DaxFormatterLineStyle.ShortLine, second.MaxLineLength);
        Assert.Equal(DaxFormatterSpacingStyle.SpaceAfterFunction, first.SkipSpaceAfterFunctionName);
        Assert.Equal(DaxFormatterSpacingStyle.NoSpaceAfterFunction, second.SkipSpaceAfterFunctionName);
        Assert.Equal(3, second.Dax.Count);
    });

    [Fact]
    public Task Failure_ShowsMessageWithoutOpenMeasure() => RunAsync(async webView =>
    {
        _daxFormatterClient.Exception = new HttpRequestException(HttpRequestError.ConnectionError, "No such host.");
        await OpenReportAsync(webView);

        await webView.ClickAsync(AnalyzeNow);
        await CloseConfirmDialogAsync(webView, "ok");

        await webView.WaitForElementAsync($"{PreviewArea} .copy-error");
        var text = await webView.ReadTextAsync(PreviewArea);
        Assert.Contains("Bravo cannot connect to the DAX Formatter service.", text);
        Assert.Contains("No such host.", text);
        Assert.True(await webView.HasStateAsync(PreviewArea, "getClientRects().length > 0"));
        await webView.WaitForStatusAsync("Total Amount", "");
        await webView.WaitForSummaryAsync(
            "Your dataset contains 2 measures: 0 with errors, 0 to format, 2 to analyze (analyze now).");

        _daxFormatterClient.Exception = null;
        await webView.ClickAsync($"{PreviewArea} .retry-preview");

        await webView.WaitForStatusAsync("Average Amount", "icon-completed");
        Assert.True(await webView.HasStateAsync($"{Page} .preview", "hidden"));
    });

    [Fact]
    public Task Failure_IsForgottenWhenListChanges() => RunAsync(async webView =>
    {
        await webView.ChangeOptionAsync("daxformatter-includetimeintelligence", "true");
        _daxFormatterClient.Exception = new HttpRequestException(HttpRequestError.ConnectionError);
        await OpenReportAsync(webView, AllMeasures);
        await webView.OpenPreviewAsync("Total Amount");
        await webView.ClickAsync(PreviewAll);
        await webView.WaitForElementAsync($"{PreviewArea} .retry-preview");

        // Otherwise, Retry would send a measure that isn't in the list any more.
        await webView.ChangeOptionAsync("daxformatter-includetimeintelligence", "false");

        await webView.WaitForMeasuresAsync(ReportMeasures);
        Assert.True(await webView.HasStateAsync($"{Page} .preview", "hidden"));
        await webView.OpenPreviewAsync("Total Amount");
        Assert.False(await webView.ExistsAsync($"{PreviewArea} .retry-preview"));
        await AssertNothingElseIsSentAsync(1);
    });

    [Fact]
    public Task Failure_RetriesOnlyListedMeasures() => RunAsync(async webView =>
    {
        await webView.ChangeOptionAsync("daxformatter-includetimeintelligence", "true");
        _daxFormatterClient.Exception = new HttpRequestException(HttpRequestError.ConnectionError);
        _daxFormatterClient.IsBusy = true;
        await OpenReportAsync(webView, AllMeasures);
        await webView.OpenPreviewAsync("Total Amount");
        await webView.ClickAsync(PreviewAll);
        await WaitForRequestsAsync(1);

        // The request fails after one of its measures has left the list.
        await webView.ChangeOptionAsync("daxformatter-includetimeintelligence", "false");
        await webView.WaitForMeasuresAsync(ReportMeasures);
        _daxFormatterClient.IsBusy = false;
        await webView.WaitForElementAsync($"{PreviewArea} .retry-preview");
        await webView.ClickAsync($"{PreviewArea} .retry-preview");

        await WaitForRequestsAsync(2);
        Assert.Equal(s_reportExpressions, _daxFormatterClient.SentExpressions[1]);
    });

    [Fact]
    public Task Failure_KeepsEarlierPreviews() => RunAsync(async webView =>
    {
        await OpenReportAsync(webView);
        await webView.OpenPreviewAsync("Average Amount");
        await webView.ClickAsync(Preview);
        await webView.WaitForStatusAsync("Average Amount", "icon-completed");
        await webView.OpenPreviewAsync("Total Amount");
        _daxFormatterClient.Exception = new TaskCanceledException("Too late", new TimeoutException());

        await webView.ClickAsync(Preview);

        await webView.WaitForElementAsync($"{PreviewArea} .copy-error");
        Assert.Contains(
            "The DAX Formatter service did not respond in time.",
            await webView.ReadTextAsync(PreviewArea));
        await webView.WaitForStatusAsync("Average Amount", "icon-completed");
        await webView.OpenPreviewAsync("Average Amount");
        await webView.WaitForCodeAsync("formatted", "AVERAGE ( Sales[Amount] )");
        Assert.True(await webView.HasStateAsync(PreviewArea, "hidden"));
    });

    [Fact]
    public Task Failure_StaysOnItsPage() => RunAsync(async webView =>
    {
        _daxFormatterClient.IsBusy = true;
        _daxFormatterClient.Exception = new HttpRequestException(HttpRequestError.ConnectionError);
        await OpenReportAsync(webView);
        await webView.OpenPreviewAsync("Total Amount");
        await webView.ClickAsync(Preview);
        await WaitForRequestsAsync(1);

        await webView.ClickAsync("#item-AnalyzeModel");
        _daxFormatterClient.IsBusy = false;
        await webView.WaitForElementAsync($"{PreviewArea} .copy-error");

        Assert.False(await webView.ExistsAsync(ErrorDialog));
        Assert.True(await webView.HasStateAsync(".analyze-model", "getClientRects().length > 0"));
        Assert.False(await webView.HasStateAsync(".dax-formatter", "getClientRects().length > 0"));
    });

    [Fact]
    public Task CloseTab_ForgetsRequest() => RunAsync(async webView =>
    {
        _daxFormatterClient.IsBusy = true;
        _daxFormatterClient.Exception = new HttpRequestException(HttpRequestError.ConnectionError);
        await OpenReportAsync(webView);
        await webView.OpenPreviewAsync("Total Amount");
        await webView.ClickAsync(PreviewAll);
        await WaitForRequestsAsync(1);
        await webView.ExecuteScriptAsync(
            "window.failures = []; addEventListener('error', e => failures.push(e.error?.stack ?? e.message)); "
                + "addEventListener('unhandledrejection', e => failures.push(e.reason?.stack ?? String(e.reason)))");

        await webView.CloseTabAsync();
        _daxFormatterClient.IsBusy = false;
        // The closed page no longer follows the options.
        await webView.ChangeOptionAsync("daxformatter-linestyle", "'1'");
        await webView.ChangeOptionAsync("daxformatter-includetimeintelligence", "true");
        await AssertNothingElseIsSentAsync(1);

        Assert.False(await webView.ExistsAsync(ErrorDialog));
        Assert.Equal("", await webView.EvaluateAsync("failures.join()"));
    });

    [Fact]
    public Task CloseOtherTabs_SendsNothingForClosedTab() => RunAsync(async webView =>
    {
        string[] fileNames = ["First.vpax", "Second.vpax", "Third.vpax"];
        for (var i = 0; i < fileNames.Length; i++)
        {
            await webView.DropFileAsync(SampleVpaxFile.Create(), fileNames[i]);
            await webView.WaitUntilAsync(
                $"document.querySelectorAll('.analyze-model .tabulator-table').length === {i + 1}");
        }

        await webView.ChangeOptionAsync("preview", "true");
        await webView.ClickTabAsync("First.vpax");
        await webView.OpenFormatDaxAsync(AllMeasures);
        await webView.WaitForStatusAsync("Total Amount", "icon-unformatted");

        // Bravo closes the first tab, and then the second one, which comes to the front for an instant.
        await webView.CloseOtherTabsAsync("Third.vpax");

        await webView.WaitForStatusAsync("Total Amount", "icon-unformatted");
        await AssertNothingElseIsSentAsync(2);
    });

    [Fact]
    public Task Sync_RemovesPreviewsOnlyWhenMeasureChanged() => RunAsync(async webView =>
    {
        await OpenReportAsync(webView);
        await webView.OpenPreviewAsync("Total Amount");
        await webView.ClickAsync(PreviewAll);
        await webView.WaitForStatusAsync("Total Amount", "icon-unformatted");

        // A data refresh.
        var daxModel = SampleDaxModel.Create();
        daxModel.Tables[0].RowsCount = 2000;
        _engineClient.DaxModel = daxModel;
        await SyncAsync(webView);
        await webView.WaitForStatusAsync("Total Amount", "icon-unformatted");

        SetExpression("Total Amount", "MAX(Sales[Amount])");
        await SyncAsync(webView);
        await webView.WaitForStatusAsync("Total Amount", "");
        await webView.WaitForStatusAsync("Average Amount", "");
        await webView.ClickAsync("#item-current");
        await webView.ClickMeasureAsync("Total Amount");
        await webView.WaitForCodeAsync("current", "MAX(Sales[Amount])");
        await AssertNothingElseIsSentAsync(1);
    });

    [Fact]
    public Task Sync_IgnoresPreviewOfOldMeasure() => RunAsync(async webView =>
    {
        _daxFormatterClient.IsBusy = true;
        await OpenReportAsync(webView);
        await webView.OpenPreviewAsync("Total Amount");
        await webView.ClickAsync(PreviewAll);
        await WaitForRequestsAsync(1);

        SetExpression("Total Amount", "MAX(Sales[Amount])");
        await SyncAsync(webView);
        _daxFormatterClient.IsBusy = false;

        await webView.WaitForStatusAsync("Total Amount", "");
        await webView.WaitForSummaryAsync(
            "Your dataset contains 2 measures: 0 with errors, 0 to format, 2 to analyze (analyze now).");
    });

    [Fact]
    public Task ClosedReport_KeepsListAndPreview() => RunAsync(async webView =>
    {
        await webView.OpenReportAsync("Sales");
        await webView.WaitForModelAsync();

        // The user goes to Format DAX for the first time after closing the report.
        _instanceDiscovery.Instances = [];
        await webView.ClickAsync(".analyze-model .ctrl-sync");
        await webView.WaitUntilAsync("!document.querySelector('.analyze-model .orphan.badge').hidden");
        await webView.OpenFormatDaxAsync(ReportMeasures);
        await webView.OpenPreviewAsync("Total Amount");
        await webView.ClickAsync(Preview);

        await webView.WaitForCodeAsync("formatted", "SUM ( Sales[Amount] )");
        Assert.False(await webView.HasStateAsync($"{Page} .orphan.badge", "hidden"));
        Assert.True(await webView.HasStateAsync(SyncButton, "hidden"));
    });

    [Fact]
    public Task Dictionary_BringsRealNamesBackAndRemovesPreviews() => RunAsync(async webView =>
    {
        var (file, dictionary) = SampleVpaxFile.CreateObfuscated();
        await webView.DropFileAsync(file, "Model.ovpax");
        await webView.WaitForModelAsync();
        await webView.ClickAsync("#item-DaxFormatter");
        await webView.WaitUntilAsync($"document.querySelectorAll('{Page} .tabulator-row').length === 3");
        await webView.ClickAsync($"{Page} .tabulator-row");
        await webView.ClickAsync("#item-formatted");
        await webView.ClickAsync(PreviewAll);
        await webView.WaitForRemovalAsync(AnalyzeNow);
        Assert.DoesNotContain("Amount", await webView.ReadTextAsync($"{Page} .tabulator-table"));

        await webView.ClickAsync($"{Page} .obfuscated.badge");
        const string DropArea = "document.querySelector('#dialog-deobfuscate .drop-area')";
        await webView.WaitUntilAsync($"{DropArea} !== null");
        await webView.DropFileAsync(dictionary, "Model.ovpax.dict", DropArea);

        await webView.WaitForMeasuresAsync(AllMeasures);
        await webView.WaitForSummaryAsync(
            "Your dataset contains 3 measures: 0 with errors, 0 to format, 3 to analyze (analyze now).");
        Assert.True(await webView.HasStateAsync($"{Page} .obfuscated.badge", "hidden"));
        await webView.ClickAsync("#item-current");
        await webView.ClickMeasureAsync("Total Amount");
        await webView.WaitForCodeAsync("current", "SUM(Sales[Amount])");
        await AssertNothingElseIsSentAsync(1);
    });

    [Fact]
    public Task Search_LooksAtNamesAndFilterHidesFormattedMeasures() => RunAsync(async webView =>
    {
        await OpenReportAsync(webView);
        await SearchAsync(webView, "total");
        await webView.WaitForMeasuresAsync("Total Amount");
        // This word is in the DAX of both measures, but not in their names.
        await SearchAsync(webView, "sales");
        await webView.WaitForMeasuresAsync("");
        await SearchAsync(webView, "");

        await webView.OpenPreviewAsync("Total Amount");
        await webView.ClickAsync(PreviewAll);
        await webView.WaitForStatusAsync("Average Amount", "icon-completed");
        await webView.ClickAsync($"{Page} .filter-measures-with-errors");

        await webView.WaitForMeasuresAsync("Total Amount");
    });

    [Fact]
    public Task FormatOnline_OpensBrowser() => RunAsync(async webView =>
    {
        SetExpression("Total Amount", "SUM(Sales[Amount]) + \"A&B\"");
        await OpenReportAsync(webView);
        await webView.OpenPreviewAsync("Total Amount");

        await webView.ClickAsync("#body-formatted .open-with-dax-formatter");

        await Wait.UntilAsync(() => _browserLauncher.Addresses.Count == 1);
        var address = _browserLauncher.Addresses[0].AbsoluteUri;
        Assert.StartsWith(
            "https://www.daxformatter.com/?fx=Total%20Amount%20%3D%20SUM(Sales%5BAmount%5D)%20%2B%20%22A%26B%22"
                + "&r=Auto&s=&l=long&",
            address);
        await AssertNothingElseIsSentAsync(0);
    });

    [Fact]
    public Task FormatOnline_SaysThatMeasureIsTooLong() => RunAsync(async webView =>
    {
        SetExpression("Total Amount", string.Join('+', Enumerable.Repeat("SUM(Sales[Amount])", 500)));
        await OpenReportAsync(webView);
        await webView.OpenPreviewAsync("Total Amount");

        await webView.ClickAsync("#body-formatted .open-with-dax-formatter");

        Assert.Contains(
            "This measure is too long to be sent to www.daxformatter.com in an address.",
            await webView.ReadTextAsync("#dialog-measure-too-long"));
        Assert.Empty(_browserLauncher.Addresses);
    });

    [Fact]
    public Task Link_OpensBrowser() => RunAsync(async webView =>
    {
        await OpenReportAsync(webView);

        await webView.ClickAsync($"{Page} .show-data-usage");
        await webView.WaitForElementAsync("#dialog-data-usage .link");
        await webView.ClickAsync("#dialog-data-usage .link");

        await Wait.UntilAsync(() => _browserLauncher.Addresses.Count == 1);
        Assert.Equal(new Uri("https://www.daxformatter.com"), _browserLauncher.Addresses[0]);
    });

    private static async Task CloseConfirmDialogAsync(WebViewControl webView, string action)
    {
        await webView.WaitForElementAsync(ConfirmDialog);
        await webView.ClickAsync($"{ConfirmDialog} .button[data-action={action}]");
        await webView.WaitForRemovalAsync(ConfirmDialog);
    }

    private static async Task OpenReportAsync(WebViewControl webView, string measures = ReportMeasures)
    {
        await webView.OpenReportAsync("Sales");
        await webView.WaitForModelAsync();
        await webView.OpenFormatDaxAsync(measures);
    }

    private static Task SearchAsync(WebViewControl webView, string text)
    {
        var searchBox = $"document.querySelector('{Page} .search input')";

        return webView.ExecuteScriptAsync(
            $"{searchBox}.value = '{text}'; {searchBox}.dispatchEvent(new KeyboardEvent('keyup'))");
    }

    private static async Task SyncAsync(WebViewControl webView)
    {
        await webView.ClickAsync(SyncButton);
        await webView.WaitForRemovalAsync(".syncing");
    }

    /// <summary>
    /// Checks that Bravo doesn't call the service again. The page never waits longer than this before it sends.
    /// </summary>
    private async Task AssertNothingElseIsSentAsync(int requestCount)
    {
        await Task.Delay(TimeSpan.FromMilliseconds(700), TestContext.Current.CancellationToken);

        Assert.Equal(requestCount, _daxFormatterClient.Requests.Count);
    }

    private Task RunAsync(Func<WebViewControl, Task> test)
    {
        return _fixture.RunOnHomePageAsync(test);
    }

    private void SetExpression(string measureName, string? expression)
    {
        var daxModel = SampleDaxModel.Create();
        var measure = daxModel.Tables[0].Measures.Single(measure => measure.MeasureName.Name == measureName);
        measure.MeasureExpression = DaxExpression.GetExpression(expression);
        _engineClient.DaxModel = daxModel;
    }

    private Task WaitForRequestsAsync(int count)
    {
        return Wait.UntilAsync(() => _daxFormatterClient.Requests.Count == count);
    }
}
