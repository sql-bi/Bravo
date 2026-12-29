using System;
using System.Threading.Tasks;
using Bravo.Core.Features.ManageDates;
using Bravo.Core.Policies;
using Bravo.Core.PowerBI.Desktop;
using Bravo.Tests.PowerBI.Desktop;
using Bravo.Tests.Shared;
using Bravo.Tests.Shell;
using Bravo.Tests.WebView;
using Bravo.WebView;
using Dax.Metadata;
using Xunit;
using static Bravo.Tests.Features.ManageDates.ManageDatesPageExtensions;
using static Bravo.Tests.Shell.SceneExtensions;
using ReadWriteMode = Microsoft.AnalysisServices.ReadWriteMode;
using Server = Microsoft.AnalysisServices.Tabular.Server;

namespace Bravo.Tests.Features.ManageDates;

public sealed class ManageDatesPageTests : IAsyncLifetime
{
    private const string Compatible = "This model is compatible with the Manage Dates feature.";
    private const string HasDateTables = "This model already contains some date tables compatible with Bravo.";
    private const string Incompatible =
        "This model contains some date tables that are not compatible with Bravo.";
    private const string NotApplicable = "The current settings cannot be applied.";

    private static readonly DesktopInstance s_budget = new(101, 1001, 50001, "Budget");
    private static readonly DesktopInstance s_sales = new(100, 1000, 50000, "Sales");

    private readonly FakeDesktopEngineClient _engineClient = new();
    private readonly FakeDesktopInstanceDiscovery _instanceDiscovery = new(s_sales);
    private MainFormFixture _fixture = null!;

    private Microsoft.AnalysisServices.Tabular.Model Model => _engineClient.TomDatabase.Model;

    public async ValueTask InitializeAsync()
    {
        _fixture = await MainFormFixture.StartAsync(
            instanceDiscovery: _instanceDiscovery,
            engineClient: _engineClient);
    }

    public async ValueTask DisposeAsync()
    {
        await _fixture.DisposeAsync();
    }

    [Fact]
    public Task Open_ShowsDefaultsAndSampleOfNewCalendar() => RunAsync(async webView =>
    {
        await webView.WaitForModelCheckAsync(Compatible);

        await webView.WaitForElementAsync($"{Page} .sample-data .tabulator-row");
        Assert.False(await webView.ExistsAsync($"{PreviewButton}[disabled]"));
        Assert.Equal("Standard", await webView.ReadDateOptionAsync("configurationindex"));
        await webView.OpenPaneAsync(DatePane.Interval);
        Assert.Equal("date-interval|firstyear|lastyear|scanmode", await webView.ReadVisibleDateOptionsAsync());
        Assert.Equal("", await webView.ReadDateOptionAsync("firstyear"));
        Assert.Equal("", await webView.ReadDateOptionAsync("lastyear"));
        Assert.Equal("Full", await webView.ReadDateOptionAsync("scanmode"));
        await webView.OpenPaneAsync(DatePane.Dates);
        Assert.Equal("Model language (en-US)", await webView.ReadDateOptionAsync("region"));
        Assert.Equal("Date", await webView.ReadDateOptionAsync("datetablename"));
        Assert.Equal("DateAutoTemplate", await webView.ReadDateOptionAsync("datereferencetablename"));
        await webView.OpenPaneAsync(DatePane.Holidays);
        Assert.Equal("false", await webView.ReadDateOptionAsync("holidaysenabled"));
        await webView.OpenPaneAsync(DatePane.TimeIntelligence);
        Assert.Equal("true", await webView.ReadDateOptionAsync("timeintelligenceenabled"));
        Assert.Equal("All Measures", await webView.ReadDateOptionAsync("targetmeasuresmode"));
    });

    [Fact]
    public Task Template_ShowsItsOptionsAndKeepsOthers() => RunAsync(async webView =>
    {
        await webView.WaitForModelCheckAsync(Compatible);
        await webView.ChangeDateOptionAsync("datetablename", "Calendar");

        await webView.ChangeDateOptionAsync("configurationindex", "6");

        Assert.Equal(
            "configurationindex|defaults-quarterweektype|defaults-firstfiscalmonth|defaults-firstdayofweek"
                + "|defaults-typestartfiscalyear|defaults-weeklytype",
            await webView.ReadVisibleDateOptionsAsync());
        Assert.Equal("4-4-5", await webView.ReadDateOptionAsync("defaults-quarterweektype"));
        Assert.Equal("January", await webView.ReadDateOptionAsync("defaults-firstfiscalmonth"));
        Assert.Equal("Calendar", await webView.ReadDateOptionAsync("datetablename"));
        // Only this template has the column.
        await webView.WaitForElementAsync($"{Page} .sample-data [tabulator-field=\"Fiscal Week\"]");
    });

    [Fact]
    public Task Template_RemembersOptionsThatUserChanged() => RunAsync(async webView =>
    {
        await webView.WaitForModelCheckAsync(Compatible);
        await webView.ChangeDateOptionAsync("defaults-firstdayofweek", "wednesday");

        await webView.ChangeDateOptionAsync("configurationindex", "6");
        await webView.ChangeDateOptionAsync("defaults-firstfiscalmonth", "4");
        await webView.ChangeDateOptionAsync("configurationindex", "0");

        Assert.Equal("Wednesday", await webView.ReadDateOptionAsync("defaults-firstdayofweek"));
        await webView.ChangeDateOptionAsync("configurationindex", "6");
        Assert.Equal("April", await webView.ReadDateOptionAsync("defaults-firstfiscalmonth"));
    });

    [Theory]
    [InlineData("Sales")]
    [InlineData("sales")]
    [InlineData("DATEAUTOTEMPLATE")]
    [InlineData("Holidays")]
    [InlineData(" ")]
    public Task TableName_IsRefusedIfItCannotBeUsed(string name) => RunAsync(async webView =>
    {
        await webView.WaitForModelCheckAsync(Compatible);
        await webView.OpenPaneAsync(DatePane.Dates);

        await webView.ChangeDateOptionAsync("datetablename", name);

        await webView.WaitUntilAsync(
            $"document.querySelector('{Page} #datetablename .validation-desc').innerText"
                + " === 'This name cannot be used'");
        await webView.WaitForModelCheckAsync(Incompatible);
        Assert.True(await webView.ExistsAsync($"{PreviewButton}[disabled]"));

        await webView.ChangeDateOptionAsync("datetablename", "Calendar");

        await webView.WaitForModelCheckAsync(Compatible);
        Assert.False(await webView.ExistsAsync($"{Page} #datetablename .invalid"));
    });

    [Fact]
    public Task TableName_IsAcceptedOnceOtherNameChanges() => RunAsync(async webView =>
    {
        await webView.WaitForModelCheckAsync(Compatible);
        await webView.OpenPaneAsync(DatePane.Dates);
        await webView.ChangeDateOptionAsync("datetablename", "dateautotemplate");
        await webView.WaitForModelCheckAsync(Incompatible);
        await webView.WaitForElementAsync($"{Page} #datetablename .invalid");

        await webView.ChangeDateOptionAsync("datereferencetablename", "Definition");

        await webView.WaitForModelCheckAsync(Compatible);
        await webView.WaitForRemovalAsync($"{Page} #datetablename .invalid");
    });

    [Fact]
    public Task Years_TurnScanOffOnlyTogether() => RunAsync(async webView =>
    {
        await webView.WaitForModelCheckAsync(Compatible);
        await webView.OpenPaneAsync(DatePane.Interval);
        await webView.ChangeDateOptionAsync("firstyear", "2020");
        await webView.ChangeDateOptionAsync("lastyear", "2019");
        // The last year can't come before the first one.
        Assert.Equal("2020", await webView.ReadDateOptionAsync("lastyear"));
        Assert.Equal("date-interval|firstyear|lastyear", await webView.ReadVisibleDateOptionsAsync());

        await webView.ChangeDateOptionAsync("lastyear", "");

        Assert.Equal("date-interval|firstyear|lastyear|scanmode", await webView.ReadVisibleDateOptionsAsync());
        await webView.WaitForModelCheckAsync(Compatible);
    });

    [Fact]
    public Task Open_ShowsOptionsThatBravo1Applied() => RunAsync(
        async webView =>
        {
            await webView.WaitForModelCheckAsync(HasDateTables);

            Assert.Equal("Weekly (Current)", await webView.ReadDateOptionAsync("configurationindex"));
            Assert.Equal("4-5-4", await webView.ReadDateOptionAsync("defaults-quarterweektype"));
            Assert.Equal("July", await webView.ReadDateOptionAsync("defaults-firstfiscalmonth"));
            Assert.Equal("Monday", await webView.ReadDateOptionAsync("defaults-firstdayofweek"));
            await webView.OpenPaneAsync(DatePane.Interval);
            Assert.Equal("2020", await webView.ReadDateOptionAsync("firstyear"));
            Assert.Equal("Choose Columns...", await webView.ReadDateOptionAsync("scanmode"));
            await webView.ScrollToOptionAsync("scancolumns");
            await WaitForSelectedItemAsync(webView, "scancolumns", "Sales");
            await webView.ExpandAsync(FindItem("scancolumns", "Sales"));
            await WaitForSelectedItemAsync(webView, "scancolumns", "Order Date");
            await webView.OpenPaneAsync(DatePane.Dates);
            Assert.Equal("Italian (Italy)", await webView.ReadDateOptionAsync("region"));
            Assert.True(await webView.HasStateAsync($"{Page} #datetablename .listener", "disabled"));
            await webView.OpenPaneAsync(DatePane.Holidays);
            Assert.Equal("Italy", await webView.ReadDateOptionAsync("isocountry"));
            Assert.True(await webView.HasStateAsync($"{Page} #holidaystablename .listener", "disabled"));
            await webView.OpenPaneAsync(DatePane.TimeIntelligence);
            Assert.Equal("Choose Measures...", await webView.ReadDateOptionAsync("targetmeasuresmode"));
            await webView.ScrollToOptionAsync("targetmeasures");
            await webView.WaitUntilAsync($"{FindItem("targetmeasures", "Sales")} !== undefined");
            await webView.ExpandAsync(FindItem("targetmeasures", "Sales"));
            await WaitForSelectedItemAsync(webView, "targetmeasures", "Total Amount");
            Assert.Equal(
                "false",
                await webView.ExecuteScriptAsync(
                    $"{FindItem("targetmeasures", "Average Amount")}.classList.contains('tabulator-selected')"));
        },
        prepare: () => SampleDateModel.ApplyTo(Model));

    [Fact]
    public Task Sync_DropsOptionsThatWereNotApplied() => RunAsync(async webView =>
    {
        await webView.WaitForModelCheckAsync(Compatible);
        await webView.ChangeDateOptionAsync("datetablename", "Calendar");
        SampleDateModel.ApplyTo(Model);

        await webView.ClickAsync(SyncButton);

        await webView.WaitForModelCheckAsync(HasDateTables);
        Assert.Equal("Date", await webView.ReadDateOptionAsync("datetablename"));
        Assert.Equal("Weekly (Current)", await webView.ReadDateOptionAsync("configurationindex"));
    });

    [Fact]
    public Task Sync_DisablesPreviewUntilOptionsAreChecked() => RunAsync(async webView =>
    {
        await webView.WaitForModelCheckAsync(Compatible);
        await webView.ChangeDateOptionAsync("datetablename", "Sales");
        await webView.WaitForModelCheckAsync(Incompatible);
        _engineClient.IsCalculating = true;

        await webView.ClickAsync(SyncButton);

        await Wait.UntilAsync(() => _engineClient.RunningPreviewCount == 1);
        Assert.True(await webView.ExistsAsync($"{PreviewButton}[disabled]"));
        _engineClient.IsCalculating = false;
        await webView.WaitForModelCheckAsync(Compatible);
        Assert.False(await webView.ExistsAsync($"{PreviewButton}[disabled]"));
    });

    [Fact]
    public Task CustomTemplate_CannotBeReplaced() => RunAsync(
        async webView =>
        {
            const string Reason = "This report uses a custom date template, which Bravo does not support yet.";
            await webView.WaitForModelCheckAsync(Reason);
            Assert.True(await webView.ExistsAsync($"{PreviewButton}[disabled]"));
            Assert.Equal("R&D <b>dates</b> (Current)", await webView.ReadDateOptionAsync("configurationindex"));

            await webView.ChangeDateOptionAsync("configurationindex", "1");

            Assert.Equal("Standard", await webView.ReadDateOptionAsync("configurationindex"));
            await webView.WaitForRemovalAsync($"{Page} .model-check .message");
            await webView.WaitForModelCheckAsync(Reason);
            Assert.True(await webView.ExistsAsync($"{PreviewButton}[disabled]"));
        },
        prepare: () =>
        {
            SampleDateModel.ApplyTo(Model);
            SampleDateModel.SetConfiguration(Model, """
                {
                  "templateUri": "file:///C:/Company.package.json",
                  "isCustom": true,
                  "name": "R&D <b>dates</b>",
                  "isoCountry": "IT"
                }
                """);
        });

    [Fact]
    public Task UnreadableOptions_AreAnErrorThatUserCanRetry() => RunAsync(
        async webView =>
        {
            var text = await webView.ReadTextAsync(ErrorPage);
            Assert.Contains("Bravo cannot read the Manage Dates options that are stored in this report.", text);
            Assert.Contains("$.autoScan", text);

            SampleDateModel.SetOption(Model, "autoScan", 127);
            await webView.ClickAsync($"{ErrorPage} .retry-call");

            await webView.WaitForModelCheckAsync(HasDateTables);
        },
        prepare: () =>
        {
            SampleDateModel.ApplyTo(Model);
            SampleDateModel.SetOption(Model, "autoScan", "Full");
        });

    [Fact]
    public Task Error_ShowsReasonAsText() => RunAsync(
        async webView =>
        {
            var text = await webView.WaitForModelCheckAsync(NotApplicable);

            Assert.Contains("Power BI Desktop could not calculate the preview.", text);
            Assert.EndsWith("Not enough <b>memory</b> & time.", text!.Trim());
            Assert.Equal(
                "Unable to generate sample data.",
                await webView.ReadTextAsync($"{Page} .sample-data .error"));
            Assert.True(await webView.ExistsAsync($"{PreviewButton}[disabled]"));
        },
        prepare: () => _engineClient.PreviewFailure = DesktopReportErrors.PreviewFailed(
            new InvalidOperationException("Not enough <b>memory</b> & time.")));

    [Fact]
    public Task ChangedOption_CancelsCheckThatIsRunning() => RunAsync(async webView =>
    {
        await webView.WaitForModelCheckAsync(Compatible);
        _engineClient.IsCalculating = true;
        await webView.ChangeDateOptionAsync("datetablename", "First");
        await Wait.UntilAsync(() => _engineClient.RunningPreviewCount == 1);

        await webView.ChangeDateOptionAsync("datetablename", "Second");

        await _engineClient.PreviewCanceled.WithTimeout();
        _engineClient.IsCalculating = false;
        await webView.WaitForModelCheckAsync(Compatible);
    });

    [Fact]
    public Task Preview_ShowsWhatChanges() => RunAsync(async webView =>
    {
        await webView.WaitForModelCheckAsync(Compatible);
        await webView.ClickAsync(PreviewButton);

        const string Tables = $"{PreviewPage} .columns-browser";
        await WaitForChangeAsync(webView, Tables, "Date", "Added");
        await WaitForChangeAsync(webView, Tables, "DateAutoTemplate", "Added");
        await webView.ExecuteScriptAsync($"{FindRow(Tables, "Date")}.click()");
        await webView.WaitForElementAsync($"{PreviewPage} .table-preview .tabulator-row");
        await webView.ExecuteScriptAsync($"document.querySelectorAll('{PreviewPage} .menu .name')[1].click()");
        const string Measures = $"{PreviewPage} .measures-browser";
        await WaitForChangeAsync(webView, Measures, "Sales", "Modified");
        await webView.ExpandAsync(FindRow(Measures, "Sales"));
        await WaitForChangeAsync(webView, Measures, "Time intelligence", "Added");
        await WaitForChangeAsync(webView, Measures, "YTD Amount", "Deleted");
        Assert.Contains(
            "remember to backup your report",
            await webView.ReadTextAsync($"{PreviewPage} .backup-reminder"));
        Assert.False(_engineClient.UpdateStarted.IsCompleted);
    });

    [Fact]
    public Task Apply_WritesPreviewedOptionsAndReturnsToThem() => RunAsync(async webView =>
    {
        await webView.WaitForModelCheckAsync(Compatible);
        await webView.ChangeDateOptionAsync("datetablename", "Calendar");
        await webView.WaitForModelCheckAsync(Compatible);
        await webView.OpenDatesPreviewAsync();

        await webView.ClickAsync(ApplyButton);

        Assert.Equal(
            "Congratulations, your model was updated successfully.",
            await webView.ReadTextAsync($"{SuccessPage} p"));
        Assert.True(Model.Tables.Contains("Calendar"));
        await webView.DismissAsync();
        await webView.WaitForModelCheckAsync(HasDateTables);
        Assert.Equal("Standard (Current)", await webView.ReadDateOptionAsync("configurationindex"));
        await webView.OpenPaneAsync(DatePane.Dates);
        Assert.Equal("Calendar", await webView.ReadDateOptionAsync("datetablename"));
        Assert.True(await webView.HasStateAsync($"{Page} #datetablename .listener", "disabled"));
        // The preview would write the same options again.
        Assert.False(await webView.ExistsAsync(PreviewPage));
    });

    [Fact]
    public Task RefusedUpdate_ShowsReasonAndLeadsBackToOptions() => RunAsync(async webView =>
    {
        _engineClient.UpdateFailure = DesktopReportErrors.UpdateFailed(
            new InvalidOperationException("A <b>circular</b> dependency was detected."));
        await webView.WaitForModelCheckAsync(Compatible);
        await webView.OpenDatesPreviewAsync();

        await webView.ClickAsync(ApplyButton);

        Assert.Equal(
            "A <b>circular</b> dependency was detected.",
            await webView.ReadTextAsync($"{ErrorPage} .details-text"));
        await webView.GoBackAsync(ErrorPage);
        Assert.False(await webView.ExistsAsync(PreviewPage));
        Assert.False(await webView.ExistsAsync($"{PreviewButton}[disabled]"));
        Assert.False(Model.Tables.Contains("Date"));
    });

    [Fact]
    public Task Back_CancelsUpdateAndKeepsPreview() => RunAsync(async webView =>
    {
        _engineClient.IsRefreshing = true;
        await webView.WaitForModelCheckAsync(Compatible);
        await webView.OpenDatesPreviewAsync();
        await webView.ClickAsync(ApplyButton);
        await _engineClient.UpdateStarted.WithTimeout();

        await webView.GoBackAsync(LoadingPage);

        await _engineClient.UpdateCanceled.WithTimeout();
        Assert.False(Model.Tables.Contains("Date"));
        _engineClient.IsRefreshing = false;
        await webView.ClickAsync(ApplyButton);
        await webView.WaitForElementAsync(SuccessPage);
        Assert.True(Model.Tables.Contains("Date"));
    });

    [Fact]
    public Task Back_SynchronizesIfReportHasAlreadyChanged() => RunAsync(async webView =>
    {
        _engineClient.IsRefreshing = true;
        await webView.WaitForModelCheckAsync(Compatible);
        await webView.OpenDatesPreviewAsync();
        await webView.ClickAsync(ApplyButton);
        await _engineClient.UpdateStarted.WithTimeout();

        // The engine accepts the changes just before the user cancels them.
        SampleDateModel.ApplyTo(Model);
        await webView.GoBackAsync(LoadingPage);

        await webView.WaitForModelCheckAsync(HasDateTables);
        Assert.Equal("Weekly (Current)", await webView.ReadDateOptionAsync("configurationindex"));
        await webView.WaitForRemovalAsync(PreviewPage);
    });

    [Fact]
    public Task Apply_RepeatsSyncThatIsRunning() => RunAsync(async webView =>
    {
        await webView.WaitForModelCheckAsync(Compatible);
        await webView.OpenDatesPreviewAsync();
        _engineClient.FrozenInstances = [s_sales];
        await webView.ClickAsync(SyncButton);
        await Wait.UntilAsync(() => _engineClient.ExtractionCount == 2);

        await webView.ClickAsync(ApplyButton);
        await webView.WaitForElementAsync(SuccessPage);
        _engineClient.FrozenInstances = [];

        // The second extraction read the model before the update.
        await webView.WaitForModelCheckAsync(HasDateTables);
        Assert.Equal(3, _engineClient.ExtractionCount);
    });

    [Fact]
    public Task CloseTab_CancelsUpdate() => RunAsync(async webView =>
    {
        _engineClient.IsRefreshing = true;
        await webView.WaitForModelCheckAsync(Compatible);
        await webView.OpenDatesPreviewAsync();
        await webView.ClickAsync(ApplyButton);
        await _engineClient.UpdateStarted.WithTimeout();

        await webView.CloseTabAsync();

        await _engineClient.UpdateCanceled.WithTimeout();
        Assert.False(Model.Tables.Contains("Date"));
    });

    [Fact]
    public Task ClosedReport_DisablesApply() => RunAsync(async webView =>
    {
        await webView.WaitForModelCheckAsync(Compatible);
        await webView.OpenDatesPreviewAsync();
        Assert.False(await webView.ExistsAsync($"{ApplyButton}[disabled]"));

        _instanceDiscovery.Instances = [];

        // The page notices at once when it can't synchronize.
        await webView.ClickAsync(SyncButton);

        await webView.WaitForElementAsync($"{ApplyButton}[disabled]");
    });

    [Fact]
    public Task CombinedScan_IsShownAsFullAndStaysInReport() => RunAsync(
        async webView =>
        {
            await webView.WaitForModelCheckAsync(HasDateTables);
            await webView.OpenPaneAsync(DatePane.Interval);
            Assert.Equal("Full", await webView.ReadDateOptionAsync("scanmode"));
            await webView.OpenDatesPreviewAsync();

            await webView.ClickAsync(ApplyButton);

            await webView.WaitForElementAsync(SuccessPage);
            Assert.Equal(3, (int)DateConfigurationProperty.Read(Model)!.AutoScan!);
        },
        prepare: () =>
        {
            SampleDateModel.ApplyTo(Model);
            SampleDateModel.SetOption(Model, "autoScan", 3);
        });

    [Fact]
    public Task DoubleClickOnBack_LeavesPreviewWithoutErrors() => RunAsync(async webView =>
    {
        await webView.WaitForModelCheckAsync(Compatible);
        await webView.OpenDatesPreviewAsync();
        await webView.ExecuteScriptAsync(
            "window.failures = []; addEventListener('error', e => failures.push(e.message))");

        await webView.ExecuteScriptAsync(
            $"for (const click of [1, 2]) document.querySelector('{PreviewPage} .go-back').click()");

        await webView.WaitForRemovalAsync(PreviewPage);
        await Task.Delay(TimeSpan.FromMilliseconds(500), TestContext.Current.CancellationToken);
        Assert.Equal("", await webView.EvaluateAsync("failures.join()"));
    });

    [Fact]
    public Task Back_CancelsPreviewOfItsTabOnly() => RunAsync(async webView =>
    {
        await webView.WaitForModelCheckAsync(Compatible);
        _engineClient.IsCalculating = true;
        await webView.ClickAsync(PreviewButton);
        await Wait.UntilAsync(() => _engineClient.RunningPreviewCount == 1);
        _instanceDiscovery.Instances = [s_sales, s_budget];
        await webView.OpenReportAsync("Budget");
        // The new tab opens on the same page.
        await Wait.UntilAsync(() => _engineClient.RunningPreviewCount == 2);

        await webView.ClickTabAsync("Sales");
        await webView.ClickAsync($"{PreviewPage} .go-back");

        await Wait.UntilAsync(() => _engineClient.RunningPreviewCount == 1);
        _engineClient.IsCalculating = false;
        await webView.ClickTabAsync("Budget");
        await webView.WaitForModelCheckAsync(Compatible);
    });

    [Fact]
    public Task CloseTab_CancelsPreview() => RunAsync(async webView =>
    {
        await webView.WaitForModelCheckAsync(Compatible);
        _engineClient.IsCalculating = true;
        await webView.ClickAsync(PreviewButton);
        await Wait.UntilAsync(() => _engineClient.RunningPreviewCount == 1);

        await webView.CloseTabAsync();

        await Wait.UntilAsync(() => _engineClient.RunningPreviewCount == 0);
    });

    [Fact]
    public Task CloseTab_CancelsCheckThatHasNotStarted() => RunAsync(async webView =>
    {
        await webView.WaitForModelCheckAsync(Compatible);
        _engineClient.IsCalculating = true;
        // The check waits a second and a half for other changes.
        await webView.ChangeDateOptionAsync("datetablename", "Calendar");

        await webView.CloseTabAsync();

        await Task.Delay(TimeSpan.FromSeconds(3), TestContext.Current.CancellationToken);
        Assert.Equal(0, _engineClient.RunningPreviewCount);
    });

    [Fact]
    public Task ClosedReport_DisablesPreview() => RunAsync(async webView =>
    {
        await webView.WaitForModelCheckAsync(Compatible);
        _instanceDiscovery.Instances = [];

        // The page notices at once when it can't synchronize.
        await webView.ClickAsync(SyncButton);

        await webView.WaitForModelCheckAsync("This model is no longer available.");
        Assert.True(await webView.ExistsAsync($"{PreviewButton}[disabled]"));
    });

    [Theory]
    [InlineData(true, "Models with auto date/time option enabled are not supported.")]
    [InlineData(false, "This feature is supported only by databases that have at least one table.")]
    public Task UnsupportedModel_ShowsReason(bool hasAutoDateTables, string reason)
    {
        var model = SampleDaxModel.Create();
        if (hasAutoDateTables)
        {
            model.Tables.Add(new Table(model)
            {
                TableName = new DaxName("LocalDateTable_1"),
                IsLocalDateTable = true,
            });
        }
        else
        {
            model.Tables.Clear();
        }

        _engineClient.DaxModel = model;

        return _fixture.RunOnHomePageAsync(async webView =>
        {
            await webView.OpenReportAsync("Sales");
            // The first page, which appears when the model is loaded.
            await webView.WaitForElementAsync(".analyze-model .summary");

            await webView.ClickAsync("#item-ManageDates");

            Assert.Contains(reason, await webView.ReadTextAsync($"{Page} .unsupported-scene"));
        });
    }

    [Fact]
    public Task ReportServer_IsNotSupported()
    {
        // A server that isn't connected isn't in the mode of the regular Power BI Desktop.
        new Server().Databases.Add(_engineClient.TomDatabase);

        return _fixture.RunOnHomePageAsync(async webView =>
        {
            await webView.OpenReportAsync("Sales");
            await webView.WaitForModelAsync();

            await webView.ClickAsync("#item-ManageDates");

            Assert.Contains(
                "This feature is supported only by models in Power BI Desktop mode.",
                await webView.ReadTextAsync($"{Page} .unsupported-scene"));
        });
    }

    [Fact]
    public Task ReadOnlyModel_HasNoPreview() => RunAsync(
        async webView =>
        {
            await webView.WaitForModelCheckAsync("This model is no longer available.");

            Assert.True(await webView.ExistsAsync($"{PreviewButton}[disabled]"));
            await webView.WaitForElementAsync($"{Page} .sample-data .tabulator-row");
        },
        prepare: () => _engineClient.TomDatabase.ReadWriteMode = ReadWriteMode.ReadOnly);

    [Fact]
    public async Task Policy_LeavesNoTemplates()
    {
        var policies = new ApplicationPolicies
        {
            BuiltInTemplatesEnabled = false,
        };
        await using var fixture = await MainFormFixture.StartAsync(
            new FakePolicyReader(policies),
            _instanceDiscovery,
            _engineClient);

        await fixture.RunOnHomePageAsync(async webView =>
        {
            await webView.OpenManageDatesAsync("Sales");

            Assert.Contains(
                "Check whether the administrator has disabled them.",
                await webView.ReadTextAsync(ErrorPage));
        });
    }

    private static Task WaitForChangeAsync(WebViewControl webView, string list, string name, string change)
    {
        return webView.WaitUntilAsync($"{FindRow(list, name)}?.querySelector('.status-{change}') instanceof Element");
    }

    private static Task WaitForSelectedItemAsync(WebViewControl webView, string option, string name)
    {
        return webView.WaitUntilAsync(
            $"{FindItem(option, name)}?.classList.contains('tabulator-selected') === true");
    }

    private Task RunAsync(Func<WebViewControl, Task> test, Action? prepare = null)
    {
        prepare?.Invoke();

        return _fixture.RunOnHomePageAsync(async webView =>
        {
            await webView.OpenManageDatesAsync("Sales");
            await test(webView);
        });
    }
}
