using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using Bravo.Core.PowerBI.Desktop;
using Bravo.Tests.PowerBI.Desktop;
using Bravo.Tests.Shared;
using Bravo.Tests.Shell;
using Bravo.Tests.WebView;
using Bravo.WebView;
using Microsoft.AnalysisServices.Tabular;
using Xunit;
using static Bravo.Tests.Features.FormatDax.FormatDaxPageExtensions;
using static Bravo.Tests.Shell.SceneExtensions;

namespace Bravo.Tests.Features.FormatDax;

public sealed class FormatSelectedTests : IAsyncLifetime
{
    // The measures before and after the fake service formats them with the default options.
    private const string FormattedAverage = "\nAVERAGE ( Sales[Amount] )";
    private const string FormattedTotal = "\nSUM ( Sales[Amount] )";
    private const string OriginalAverage = "AVERAGE ( Sales[Amount] )";
    private const string OriginalTotal = "SUM(Sales[Amount])";

    private static readonly DesktopInstance s_sales = new(100, 1000, 50000, "Sales");

    private readonly FakeDaxFormatterClient _daxFormatterClient = new();
    private readonly FakeDesktopEngineClient _engineClient = new();
    private readonly FakeDesktopInstanceDiscovery _instanceDiscovery = new(s_sales);
    private MainFormFixture _fixture = null!;

    private MeasureCollection Measures => _engineClient.Measures;

    public async ValueTask InitializeAsync()
    {
        _fixture = await MainFormFixture.StartAsync(
            instanceDiscovery: _instanceDiscovery,
            engineClient: _engineClient,
            daxFormatterClient: _daxFormatterClient);
    }

    public ValueTask DisposeAsync()
    {
        return _fixture.DisposeAsync();
    }

    [Fact]
    public Task Click_WritesOnlySelectedMeasures() => RunAsync(async webView =>
    {
        await webView.WaitForSelectionAsync(0);
        await webView.ClickCheckboxAsync("Total Amount");
        await webView.WaitForSelectionAsync(1);
        await webView.ClickAsync(FormatSelected);

        await AssertSuccessAsync(webView, "Congratulations, 1 measure was formatted successfully.");
        Assert.Equal(FormattedTotal, Measures["Total Amount"].Expression);
        Assert.Equal(OriginalAverage, Measures["Average Amount"].Expression);
        Assert.Equal([[OriginalTotal]], _daxFormatterClient.SentExpressions);
        await webView.DismissAsync();
        await webView.WaitForStatusAsync("Total Amount", "icon-completed");
        await webView.WaitForSelectionAsync(0);
        await webView.WaitForSummaryAsync(
            "Your dataset contains 2 measures: 0 with errors, 0 to format, 1 to analyze (analyze now).");
        await webView.ClickMeasureAsync("Total Amount");
        await webView.WaitForCodeAsync("current", "SUM ( Sales[Amount] )");
    });

    [Fact]
    public Task Click_NeedsNoSyncAfterUpdate() => RunAsync(async webView =>
    {
        await FormatAsync(webView, "Total Amount");
        await webView.DismissAsync();

        await webView.ClickAsync(HeaderCheckbox);
        await webView.WaitForSelectionAsync(2);
        await webView.ClickAsync(FormatSelected);

        await AssertSuccessAsync(webView, "Congratulations, 2 measures were formatted successfully.");
        Assert.Equal(FormattedTotal, Measures["Total Amount"].Expression);
        Assert.Equal(FormattedAverage, Measures["Average Amount"].Expression);
        // The first measure still has its preview.
        Assert.Equal([[OriginalTotal], [OriginalAverage]], _daxFormatterClient.SentExpressions);
    });

    [Fact]
    public Task Click_WritesMeasuresThatSearchHides() => RunAsync(async webView =>
    {
        await webView.ClickCheckboxAsync("Total Amount");
        await webView.SearchAsync("Average");
        await webView.WaitForMeasuresAsync("Average Amount");
        await webView.WaitForSelectionAsync(1);
        await webView.ClickCheckboxAsync("Average Amount");
        await webView.WaitForSelectionAsync(2);
        await webView.ClickAsync(FormatSelected);

        await AssertSuccessAsync(webView, "Congratulations, 2 measures were formatted successfully.");
        Assert.Equal(FormattedTotal, Measures["Total Amount"].Expression);
        Assert.Equal(FormattedAverage, Measures["Average Amount"].Expression);
    });

    [Fact]
    public Task HeaderCheckbox_SelectsListedMeasuresOrClearsSelection() => RunAsync(async webView =>
    {
        await webView.SearchAsync("Total");
        await webView.WaitForMeasuresAsync("Total Amount");
        await webView.ClickAsync(HeaderCheckbox);
        await webView.WaitForSelectionAsync(1);

        // It clears the measures that the search hides too, as in Bravo 1.x.
        await webView.SearchAsync("Average");
        await webView.WaitForMeasuresAsync("Average Amount");
        await webView.ClickAsync(HeaderCheckbox);

        await webView.WaitForSelectionAsync(0);
    });

    [Fact]
    public Task Selection_EndsWhenListChanges() => RunAsync(async webView =>
    {
        await webView.ClickAsync(HeaderCheckbox);
        await webView.WaitForSelectionAsync(2);
        await webView.SyncFormatDaxAsync();
        await webView.WaitForSelectionAsync(0);

        await webView.ChangeOptionAsync("daxformatter-includetimeintelligence", "true");
        await webView.WaitForMeasuresAsync("Average Amount|Total Amount|YTD Amount");
        await webView.ClickCheckboxAsync("YTD Amount");
        await webView.WaitForSelectionAsync(1);
        await webView.ChangeOptionAsync("daxformatter-includetimeintelligence", "false");

        await webView.WaitForMeasuresAsync(ReportMeasures);
        await webView.WaitForSelectionAsync(0);
    });

    [Fact]
    public Task Click_SendsNothingIfEveryMeasureHasPreview() => RunAsync(async webView =>
    {
        // "Auto" would pick the European separators for a request that starts with this measure.
        const string Expression = "FORMAT([Total Amount],\"0;-0;-\")";
        Measures["Average Amount"].Expression = Expression;
        await webView.SyncFormatDaxAsync();
        await webView.OpenPreviewAsync("Total Amount");
        await webView.ClickAsync(PreviewAll);
        await webView.WaitForStatusAsync("Average Amount", "icon-unformatted");

        await FormatAsync(webView, "Average Amount");

        Assert.Equal("\nFORMAT ( [Total Amount], \"0;-0;-\" )", Measures["Average Amount"].Expression);
        Assert.Single(_daxFormatterClient.Requests);
    });

    [Fact]
    public Task Click_SendsMeasureAgainIfOptionHasChanged() => RunAsync(async webView =>
    {
        await webView.OpenPreviewAsync("Total Amount");
        await webView.ClickAsync(PreviewAll);
        await webView.WaitForStatusAsync("Total Amount", "icon-unformatted");
        await webView.ChangeOptionAsync("daxformatter-linestyle", "'1'");

        await FormatAsync(webView, "Total Amount");

        Assert.Equal(2, _daxFormatterClient.Requests.Count);
        Assert.Equal([OriginalTotal], _daxFormatterClient.SentExpressions[1]);
    });

    [Fact]
    public Task AutomaticPreview_SendsNothingAfterUpdate() => RunAsync(async webView =>
    {
        await webView.ChangeOptionAsync("preview", "true");
        await webView.WaitForStatusAsync("Total Amount", "icon-unformatted");

        await FormatAsync(webView, "Total Amount");
        await webView.DismissAsync();
        await webView.SyncFormatDaxAsync();

        await webView.WaitForStatusAsync("Total Amount", "icon-completed");
        await _daxFormatterClient.AssertNothingElseIsSentAsync(1);
    });

    [Fact]
    public Task AutomaticPreview_DoesNotRepeatMeasuresWithErrors() => RunAsync(async webView =>
    {
        Measures["Average Amount"].Expression = "1 *";
        await webView.SyncFormatDaxAsync();
        await webView.ChangeOptionAsync("preview", "true");
        await webView.WaitForStatusAsync("Average Amount", "icon-alert");
        await _daxFormatterClient.AssertNothingElseIsSentAsync(1);

        // Only the click sends the measure again.
        await webView.ClickCheckboxAsync("Average Amount");
        await webView.ClickAsync(FormatSelected);
        await webView.WaitForElementAsync(ErrorPage);
        await webView.GoBackAsync(ErrorPage);

        await _daxFormatterClient.AssertNothingElseIsSentAsync(2);
        Assert.Equal(["1 *"], _daxFormatterClient.SentExpressions[1]);
    });

    [Fact]
    public Task ChangedMeasure_StopsUpdateAndKeepsSelection() => RunAsync(async webView =>
    {
        Measures["Average Amount"].Expression = "1";
        await webView.ClickAsync(HeaderCheckbox);
        await webView.ClickAsync(FormatSelected);

        await AssertErrorAsync(webView, "Synchronize, and then try again.", "'Sales'[Average Amount]");
        Assert.Equal(OriginalTotal, Measures["Total Amount"].Expression);
        Assert.Equal("1", Measures["Average Amount"].Expression);
        await webView.GoBackAsync(ErrorPage);
        await webView.WaitForSelectionAsync(2);
    });

    [Fact]
    public Task SyntaxError_StopsUpdateUntilUserLeavesMeasureOut() => RunAsync(async webView =>
    {
        Measures["Average Amount"].Expression = "1 *";
        await webView.SyncFormatDaxAsync();
        await webView.ClickAsync(HeaderCheckbox);
        await webView.ClickAsync(FormatSelected);

        await AssertErrorAsync(webView, "one or more measures contain errors", "'Sales'[Average Amount]");
        Assert.False(_engineClient.UpdateStarted.IsCompleted);
        await webView.GoBackAsync(ErrorPage);
        await webView.WaitForStatusAsync("Average Amount", "icon-alert");
        await webView.WaitForSelectionAsync(2);
        await webView.ClickCheckboxAsync("Average Amount");
        await webView.WaitForSelectionAsync(1);
        await webView.ClickAsync(FormatSelected);

        await AssertSuccessAsync(webView, "Congratulations, 1 measure was formatted successfully.");
        Assert.Equal(FormattedTotal, Measures["Total Amount"].Expression);
        Assert.Equal("1 *", Measures["Average Amount"].Expression);
        Assert.Single(_daxFormatterClient.Requests);
    });

    [Fact]
    public Task SyntaxErrors_AreNamedTogether() => RunAsync(async webView =>
    {
        Measures["Average Amount"].Expression = "1 *";
        Measures["Total Amount"].Expression = "2 *";
        await webView.SyncFormatDaxAsync();
        await webView.OpenPreviewAsync("Average Amount");
        await webView.ClickAsync(Preview);
        await webView.WaitForStatusAsync("Average Amount", "icon-alert");

        await webView.ClickCheckboxAsync("Average Amount");
        await webView.ClickCheckboxAsync("Total Amount");
        await webView.ClickAsync(FormatSelected);

        await AssertErrorAsync(
            webView,
            "one or more measures contain errors",
            "'Sales'[Average Amount], 'Sales'[Total Amount]");
        Assert.Equal(["1 *", "2 *"], _daxFormatterClient.SentExpressions[1]);
    });

    [Fact]
    public Task SyntaxErrors_OfWrongSeparatorsGoAwayAtNextClick() => RunAsync(async webView =>
    {
        // With "Auto", this measure makes Bravo pick the European separators, which are wrong for both.
        Measures["Average Amount"].Expression = "FORMAT([Total Amount],\"0;-0;-\")";
        Measures["Total Amount"].Expression = "DIVIDE(SUM(Sales[Amount]),2)";
        await webView.SyncFormatDaxAsync();
        await webView.ClickCheckboxAsync("Average Amount");
        await webView.ClickCheckboxAsync("Total Amount");
        await webView.ClickAsync(FormatSelected);
        await AssertErrorAsync(
            webView,
            "one or more measures contain errors",
            "'Sales'[Average Amount], 'Sales'[Total Amount]");
        await webView.GoBackAsync(ErrorPage);

        await webView.ClickCheckboxAsync("Average Amount");
        await webView.WaitForSelectionAsync(1);
        await webView.ClickAsync(FormatSelected);

        await AssertSuccessAsync(webView, "Congratulations, 1 measure was formatted successfully.");
        Assert.Equal("\nDIVIDE ( SUM ( Sales[Amount] ), 2 )", Measures["Total Amount"].Expression);
        Assert.Equal(["DIVIDE(SUM(Sales[Amount]),2)"], _daxFormatterClient.SentExpressions[1]);
    });

    [Fact]
    public Task Separators_ComeFromFirstSelectedMeasure() => RunAsync(async webView =>
    {
        // Alone, this measure makes Bravo pick the European separators, which are wrong for it.
        Measures["Average Amount"].Expression = "FORMAT([Total Amount],\"0;-0;-\")";
        await webView.SyncFormatDaxAsync();
        await webView.OpenPreviewAsync("Total Amount");
        await webView.ClickAsync(Preview);
        await webView.WaitForStatusAsync("Total Amount", "icon-unformatted");

        await webView.ClickCheckboxAsync("Total Amount");
        await webView.ClickCheckboxAsync("Average Amount");
        await webView.ClickAsync(FormatSelected);

        await AssertSuccessAsync(webView, "Congratulations, 2 measures were formatted successfully.");
        // The first selected measure decides, although it already has a preview and isn't sent again.
        Assert.Equal(["FORMAT([Total Amount],\"0;-0;-\")"], _daxFormatterClient.SentExpressions[1]);
    });

    [Fact]
    public Task ServiceFailure_StopsUpdateAndKeepsSelection() => RunAsync(async webView =>
    {
        _daxFormatterClient.Exception = new TaskCanceledException("Timeout", new TimeoutException());
        await webView.ClickCheckboxAsync("Total Amount");
        await webView.ClickAsync(FormatSelected);

        await AssertErrorAsync(
            webView,
            "The DAX Formatter service did not respond in time. Try again with fewer measures.");
        Assert.False(_engineClient.UpdateStarted.IsCompleted);
        await webView.GoBackAsync(ErrorPage);
        await webView.WaitForSelectionAsync(1);
    });

    [Fact]
    public Task RefusedUpdate_ShowsMessageOfEngine() => RunAsync(async webView =>
    {
        _engineClient.UpdateFailure = DesktopReportErrors.UpdateFailed(new InvalidOperationException("The cause."));
        await webView.ClickCheckboxAsync("Total Amount");
        await webView.ClickAsync(FormatSelected);

        await AssertErrorAsync(webView, "The database update failed", "The cause.");
    });

    [Theory]
    [InlineData("")]
    [InlineData("x")]
    public Task LongError_IsShownWithEmoji(string start) => RunAsync(async webView =>
    {
        // The address of "Create issue" has only the first part of the error. With one of the two texts, that part ends
        // between the two halves of an emoji.
        var cause = start + string.Concat(Enumerable.Repeat("\U0001F4CA", 1100));
        _engineClient.UpdateFailure = DesktopReportErrors.UpdateFailed(new InvalidOperationException(cause));
        await webView.ClickCheckboxAsync("Total Amount");
        await webView.ClickAsync(FormatSelected);

        await AssertErrorAsync(webView, "The database update failed", cause);
    });

    [Fact]
    public Task ClosedReport_StopsUpdate() => RunAsync(async webView =>
    {
        await webView.ClickCheckboxAsync("Total Amount");
        _instanceDiscovery.Instances = [];
        await webView.ClickAsync(FormatSelected);

        await AssertErrorAsync(webView, "The report was closed in Power BI Desktop.");
        Assert.Equal(OriginalTotal, Measures["Total Amount"].Expression);
    });

    [Fact]
    public Task ClosedReport_DisablesButton() => RunAsync(async webView =>
    {
        await webView.ClickCheckboxAsync("Total Amount");
        await webView.WaitForSelectionAsync(1);
        _instanceDiscovery.Instances = [];

        // The page notices at once when it can't synchronize.
        await webView.ClickAsync(SyncButton);
        await webView.WaitUntilAsync($"!document.querySelector('{Page} .orphan.badge').hidden");
        await webView.ClickAsync("#dialog-error .button");
        await webView.ClickAsync(HeaderCheckbox);

        Assert.True(await webView.ExistsAsync($"{FormatSelected}[disabled]"));
    });

    [Fact]
    public Task BrokenMeasures_AreNamed() => RunAsync(async webView =>
    {
        _engineClient.UpdateErrors = new Dictionary<string, string>
        {
            ["Total Amount"] = "Column 'Amount' <b>cannot</b> be found.",
        };
        await webView.ClickAsync(HeaderCheckbox);
        await webView.ClickAsync(FormatSelected);

        await AssertSuccessAsync(webView, "2 measures were formatted, but these no longer work:");
        Assert.Equal(
            "'Sales'[Total Amount]: Column 'Amount' <b>cannot</b> be found.",
            await webView.ReadTextAsync($"{SuccessPage} .warnings"));
    });

    [Fact]
    public Task Back_CancelsRequestToService() => RunAsync(async webView =>
    {
        _daxFormatterClient.IsBusy = true;
        await webView.ClickCheckboxAsync("Total Amount");
        await webView.ClickAsync(FormatSelected);
        await _daxFormatterClient.WaitForRequestsAsync(1);

        await webView.GoBackAsync(LoadingPage);
        _daxFormatterClient.IsBusy = false;

        await webView.WaitForSelectionAsync(1);
        await AssertNothingIsWrittenAsync();
    });

    [Fact]
    public Task Back_CancelsUpdateDuringRefresh() => RunAsync(async webView =>
    {
        _engineClient.IsRefreshing = true;
        await webView.ClickCheckboxAsync("Total Amount");
        await webView.ClickAsync(FormatSelected);
        await _engineClient.UpdateStarted.WithTimeout();

        await webView.GoBackAsync(LoadingPage);
        await _engineClient.UpdateCanceled.WithTimeout();
        _engineClient.IsRefreshing = false;

        await webView.WaitForSelectionAsync(1);
        await AssertNothingIsWrittenAsync();
        await webView.ClickAsync(FormatSelected);
        await AssertSuccessAsync(webView, "Congratulations, 1 measure was formatted successfully.");
    });

    [Fact]
    public Task Back_ShowsSuccessIfEngineHasAcceptedChanges() => RunAsync(async webView =>
    {
        _engineClient.IsRefreshing = true;
        _engineClient.IgnoresUpdateCancellation = true;
        await webView.ClickCheckboxAsync("Total Amount");
        await webView.ClickAsync(FormatSelected);
        await _engineClient.UpdateStarted.WithTimeout();

        await webView.ExecuteScriptAsync(
            $"document.querySelector('{LoadingPage}').closest('.scene').querySelector('.go-back').click()");
        await _engineClient.UpdateCanceled.WithTimeout();
        Assert.Equal("Canceling...", await webView.ReadTextAsync($"{LoadingPage} .job"));

        _engineClient.IsRefreshing = false;
        await AssertSuccessAsync(webView, "Congratulations, 1 measure was formatted successfully.");
        Assert.Equal(FormattedTotal, Measures["Total Amount"].Expression);
    });

    [Fact]
    public Task Back_LeavesOtherRequestsAlone() => RunAsync(async webView =>
    {
        _daxFormatterClient.IsBusy = true;
        await webView.OpenPreviewAsync("Average Amount");
        await webView.ClickAsync(Preview);
        await webView.ClickCheckboxAsync("Total Amount");
        await webView.ClickAsync(FormatSelected);
        await _daxFormatterClient.WaitForRequestsAsync(2);

        await webView.GoBackAsync(LoadingPage);
        _daxFormatterClient.IsBusy = false;

        await webView.WaitForStatusAsync("Average Amount", "icon-completed");
    });

    [Fact]
    public Task CloseTab_WritesNothing() => RunAsync(async webView =>
    {
        _daxFormatterClient.IsBusy = true;
        await webView.ClickCheckboxAsync("Total Amount");
        await webView.ClickAsync(FormatSelected);
        await _daxFormatterClient.WaitForRequestsAsync(1);

        await webView.CloseTabAsync();
        _daxFormatterClient.IsBusy = false;

        await AssertNothingIsWrittenAsync();
        Assert.False(_engineClient.UpdateStarted.IsCompleted);
    });

    [Fact]
    public Task CloseTab_CancelsUpdateDuringRefresh() => RunAsync(async webView =>
    {
        _engineClient.IsRefreshing = true;
        await webView.ClickCheckboxAsync("Total Amount");
        await webView.ClickAsync(FormatSelected);
        await _engineClient.UpdateStarted.WithTimeout();

        await webView.CloseTabAsync();
        await _engineClient.UpdateCanceled.WithTimeout();
        _engineClient.IsRefreshing = false;

        await AssertNothingIsWrittenAsync();
    });

    [Fact]
    public Task CloseWindow_CancelsUpdate() => UIThread.RunAsync(async () =>
    {
        _engineClient.IsRefreshing = true;
        using var window = _fixture.CreateWindow();
        var webView = await window.ShowHomePageAsync();
        await webView.OpenFormatDaxOfReportAsync();
        await webView.ClickCheckboxAsync("Total Amount");
        await webView.ClickAsync(FormatSelected);
        await _engineClient.UpdateStarted.WithTimeout();

        window.Close();
        await _engineClient.UpdateCanceled.WithTimeout();
        _engineClient.IsRefreshing = false;

        await AssertNothingIsWrittenAsync();
    });

    [Fact]
    public Task Options_AreTheOnesAtClick() => RunAsync(async webView =>
    {
        _daxFormatterClient.IsBusy = true;
        await webView.ClickCheckboxAsync("Total Amount");
        await webView.ClickAsync(FormatSelected);
        await _daxFormatterClient.WaitForRequestsAsync(1);

        await webView.ChangeOptionAsync("daxformatter-linebreakstyle", "'0'");
        // This also redraws the list, and so clears the selection.
        await webView.ChangeOptionAsync("daxformatter-includetimeintelligence", "true");
        _daxFormatterClient.IsBusy = false;

        await AssertSuccessAsync(webView, "Congratulations, 1 measure was formatted successfully.");
        Assert.Equal(FormattedTotal, Measures["Total Amount"].Expression);
        Assert.Equal(OriginalAverage, Measures["Average Amount"].Expression);
    });

    [Fact]
    public Task LineBreakStyle_FollowsOption() => RunAsync(async webView =>
    {
        await webView.ChangeOptionAsync("daxformatter-linebreakstyle", "'0'");
        await FormatAsync(webView, "Total Amount");
        Assert.Equal("SUM ( Sales[Amount] )", Measures["Total Amount"].Expression);
        await webView.DismissAsync();

        Measures["YTD Amount"].Expression = "\n1";
        Measures["Average Amount"].Expression = "\n" + OriginalAverage;
        await webView.ChangeOptionAsync("daxformatter-linebreakstyle", "'2'");
        await FormatAsync(webView, "Total Amount");

        // Most measures now start on a new line.
        Assert.Equal(FormattedTotal, Measures["Total Amount"].Expression);
    });

    [Fact]
    public Task SyncOnAnotherPage_StopsUpdateOfOldExpression() => RunAsync(async webView =>
    {
        _daxFormatterClient.IsBusy = true;
        await webView.ClickCheckboxAsync("Total Amount");
        await webView.ClickAsync(FormatSelected);
        await _daxFormatterClient.WaitForRequestsAsync(1);

        // Bravo has now read the new expression, but the service is still formatting the old one.
        Measures["Total Amount"].Expression = "MAX(Sales[Amount])";
        await webView.ClickAsync("#item-AnalyzeModel");
        await webView.ClickAsync(".analyze-model .ctrl-sync");
        await webView.WaitForRemovalAsync(".syncing");
        await webView.ClickAsync("#item-DaxFormatter");
        _daxFormatterClient.IsBusy = false;

        await AssertErrorAsync(webView, "Synchronize, and then try again.", "'Sales'[Total Amount]");
        Assert.Equal("MAX(Sales[Amount])", Measures["Total Amount"].Expression);
    });

    [Fact]
    public Task SyncOnAnotherPage_KeepsExpressionWrittenInTheMeantime() => RunAsync(async webView =>
    {
        _daxFormatterClient.IsBusy = true;
        await webView.ClickCheckboxAsync("Total Amount");
        await webView.ClickAsync(FormatSelected);
        await _daxFormatterClient.WaitForRequestsAsync(1);

        // The reading starts before the update and ends after it.
        _engineClient.FrozenInstances = [s_sales];
        await webView.ClickAsync("#item-AnalyzeModel");
        await webView.ClickAsync(".analyze-model .ctrl-sync");
        await webView.ClickAsync("#item-DaxFormatter");
        _daxFormatterClient.IsBusy = false;
        await webView.WaitForElementAsync(SuccessPage);
        _engineClient.FrozenInstances = [];
        await webView.WaitForRemovalAsync(".syncing");

        await webView.DismissAsync();
        await webView.WaitForStatusAsync("Total Amount", "icon-completed");
        await webView.ClickMeasureAsync("Total Amount");
        await webView.WaitForCodeAsync("current", "SUM ( Sales[Amount] )");
    });

    [Fact]
    public Task Checkbox_LeavesButtonDisabledDuringSync() => RunAsync(async webView =>
    {
        _engineClient.FrozenInstances = [s_sales];
        await webView.ClickAsync(SyncButton);
        await webView.WaitForElementAsync(".syncing");

        await webView.ClickCheckboxAsync("Total Amount");

        Assert.True(await webView.ExistsAsync($"{FormatSelected}[disabled]"));
        // A synchronization that fails leaves the list and its selection as they were.
        _engineClient.DaxModel = DesktopReportErrors.ReadFailed(new InvalidOperationException("The cause."));
        _engineClient.FrozenInstances = [];
        await webView.WaitForRemovalAsync(".syncing");
        await webView.WaitForSelectionAsync(1);
    });

    [Fact]
    public Task LatePreview_DoesNotReplaceNewerOne() => RunAsync(async webView =>
    {
        _daxFormatterClient.IsFirstRequestSlow = true;
        await webView.OpenPreviewAsync("Total Amount");
        await webView.ClickAsync(PreviewAll);
        await _daxFormatterClient.WaitForRequestsAsync(1);
        await webView.ChangeOptionAsync("daxformatter-linestyle", "'1'");
        await FormatAsync(webView, "Total Amount");
        await webView.DismissAsync();

        _daxFormatterClient.IsFirstRequestSlow = false;
        await webView.WaitForStatusAsync("Average Amount", "icon-completed");

        // The second request already has an up-to-date preview of this measure.
        await FormatAsync(webView, "Total Amount");
        Assert.Equal(2, _daxFormatterClient.Requests.Count);
    });

    [Fact]
    public Task LatePreview_DoesNotAddErrorsToGoodOne() => RunAsync(async webView =>
    {
        // The first measure of the model makes Bravo pick the European separators for all of them.
        Measures["Total Amount"].Expression = "FORMAT(1,\"0;-0;-\")";
        Measures["Average Amount"].Expression = "DIVIDE(SUM(Sales[Amount]),2)";
        await webView.SyncFormatDaxAsync();
        _daxFormatterClient.IsFirstRequestSlow = true;
        await webView.OpenPreviewAsync("Average Amount");
        await webView.ClickAsync(PreviewAll);
        await _daxFormatterClient.WaitForRequestsAsync(1);
        await FormatAsync(webView, "Average Amount");
        await webView.DismissAsync();

        _daxFormatterClient.IsFirstRequestSlow = false;
        await webView.WaitForStatusAsync("Total Amount", "icon-alert");

        await webView.WaitForStatusAsync("Average Amount", "icon-completed");
    });

    [Fact]
    public Task DoubleClick_DoesNotDismissResult() => RunAsync(async webView =>
    {
        await FormatAsync(webView, "Total Amount");

        await webView.ExecuteScriptAsync(
            $"document.querySelector('{SuccessPage} .dismiss')"
                + ".dispatchEvent(new MouseEvent('click', { bubbles: true, detail: 2 }))");
        await Task.Delay(TimeSpan.FromMilliseconds(500), TestContext.Current.CancellationToken);

        Assert.True(await webView.ExistsAsync(SuccessPage));
    });

    private static async Task AssertErrorAsync(WebViewControl webView, string message, string? details = null)
    {
        Assert.Contains(message, await webView.ReadTextAsync($"{ErrorPage} .message"));
        if (details is not null)
        {
            Assert.Equal(details, await webView.ReadTextAsync($"{ErrorPage} .details-text"));
        }
    }

    private static async Task AssertSuccessAsync(WebViewControl webView, string message)
    {
        Assert.Equal(message, await webView.ReadTextAsync($"{SuccessPage} p"));
    }

    private static async Task FormatAsync(WebViewControl webView, string measure)
    {
        await webView.ClickCheckboxAsync(measure);
        await webView.WaitForSelectionAsync(1);
        await webView.ClickAsync(FormatSelected);
        await webView.WaitForElementAsync(SuccessPage);
    }

    /// <summary>
    /// Checks that no update arrives later. The fake engine makes one in a few milliseconds.
    /// </summary>
    private async Task AssertNothingIsWrittenAsync()
    {
        await Task.Delay(TimeSpan.FromMilliseconds(500), TestContext.Current.CancellationToken);

        Assert.Equal(OriginalTotal, Measures["Total Amount"].Expression);
        Assert.Equal(OriginalAverage, Measures["Average Amount"].Expression);
    }

    private Task RunAsync(Func<WebViewControl, Task> test)
    {
        return _fixture.RunOnHomePageAsync(async webView =>
        {
            await webView.OpenFormatDaxOfReportAsync();
            await test(webView);
        });
    }
}
