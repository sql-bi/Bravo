using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using Bravo.Core;
using Bravo.Core.Files;
using Bravo.Core.PowerBI.Desktop;
using Bravo.Tests.Features.AnalyzeModel;
using Bravo.Tests.PowerBI.Desktop;
using Bravo.Tests.Shared;
using Bravo.Tests.Shell;
using Bravo.Tests.WebView;
using Bravo.WebView;
using Dax.Metadata;
using Xunit;
using static Bravo.Tests.Features.ExportData.ExportDataPageExtensions;

namespace Bravo.Tests.Features.ExportData;

public sealed class ExportDataPageTests : IAsyncLifetime
{
    private const string AllTables = "Broken|Only measures|R&D|Remote|Sales";
    private const string BackButton = ".sheet:not([hidden]) .scene:last-child .go-back";
    private const string ErrorPage = ".error-scene";
    private const string OpenFolderLink = ".exported-data .open-path";
    private const string ProgressPage = ".loader-container .job";
    private const string ResultPage = ".exported-data";

    private static readonly DesktopInstance s_budget = new(101, 1001, 50001, "Budget");
    private static readonly DesktopInstance s_sales = new(100, 1000, 50000, "Sales");

    private readonly FakeDesktopEngineClient _engineClient = new();
    private readonly FakeFilePicker _filePicker = new();
    private readonly TemporaryFolder _folder = new();
    private readonly FakeFolderLauncher _folderLauncher = new();
    private readonly FakeDesktopInstanceDiscovery _instanceDiscovery = new(s_sales);
    private MainFormFixture _fixture = null!;

    public async ValueTask InitializeAsync()
    {
        _engineClient.DaxModel = CreateModel();
        _engineClient.Tables =
        [
            SampleTable.Create("R&D", rowCount: 1),
            SampleTable.Create("Remote", rowCount: 3),
            SampleTable.Create("Sales", rowCount: 2),
        ];
        _fixture = await MainFormFixture.StartAsync(
            instanceDiscovery: _instanceDiscovery,
            engineClient: _engineClient,
            filePicker: _filePicker,
            folderLauncher: _folderLauncher);
    }

    public async ValueTask DisposeAsync()
    {
        await _fixture.DisposeAsync();
        _folder.Dispose();
    }

    [Fact]
    public Task Open_ShowsWhichTablesCanBeExported() => RunAsync(async webView =>
    {
        await webView.WaitForSelectedTablesAsync(0);
        Assert.Equal(
            "Your dataset contains 3 tables that can be exported.",
            await webView.ReadTextAsync($"{Page} .summary"));
        Assert.Equal("Sales|2|3.91 KB", await webView.ReadTableRowAsync("Sales"));
        Assert.Equal("utf8", await webView.ReadExportOptionAsync("encoding"));
        Assert.Equal("", await webView.ReadExportOptionAsync("delimiter"));
        Assert.False(await webView.HasStateAsync($"{Page} #quotestringfields input", "checked"));
        Assert.DoesNotContain("row-disabled", await webView.DescribeTableAsync("Sales"));
        Assert.Contains("icon-type-date-table", await webView.DescribeTableAsync("Sales"));
        Assert.Contains("row-hidden", await webView.DescribeTableAsync("R&D"));
        var onlyMeasures = await webView.DescribeTableAsync("Only measures");
        Assert.Contains("row-disabled", onlyMeasures);
        Assert.EndsWith(
            "icon-alert: This table is not exportable because it does not contain any columns.",
            onlyMeasures);
        Assert.Contains(
            "icon-alert: This table cannot be exported because it contains one or more calculated column",
            await webView.DescribeTableAsync("Broken"));
        Assert.False(await webView.ExistsAsync($"{Page} .show-if-limited:not([hidden])"));
    });

    [Fact]
    public Task Selection_LeavesOutTablesThatCannotBeExported() => RunAsync(async webView =>
    {
        await webView.ClickAsync(HeaderCheckbox);
        await webView.WaitForSelectedTablesAsync(3);
        await webView.WaitUntilAsync($"document.querySelectorAll('{Page} .tabulator-selected').length === 3");
        await webView.ClickAsync(HeaderCheckbox);
        await webView.WaitForSelectedTablesAsync(0);

        await webView.ClickTableAsync("Broken");
        await webView.ClickTableAsync("Sales");

        await webView.WaitForSelectedTablesAsync(1);
        Assert.DoesNotContain("tabulator-selected", await webView.DescribeTableAsync("Broken"));
    });

    [Fact]
    public Task Search_KeepsSelectionAndStaysAfterSync() => RunAsync(async webView =>
    {
        await webView.ClickTableAsync("Sales");
        await webView.SearchTableAsync("r&d");
        await webView.WaitForTablesAsync("R&D");
        await webView.ClickAsync(HeaderCheckbox);
        // It clears the tables that the search hides too, as in Bravo 1.x.
        await webView.WaitForSelectedTablesAsync(0);
        await webView.ClickAsync(HeaderCheckbox);
        await webView.WaitForSelectedTablesAsync(1);

        await webView.SyncExportDataAsync();

        await webView.WaitForTablesAsync("R&D");
        await webView.WaitForSelectedTablesAsync(0);
    });

    [Fact]
    public Task Export_WritesSelectedTables() => RunAsync(async webView =>
    {
        await webView.ClickTableAsync("Sales");
        await webView.SearchTableAsync("R&D");
        await webView.WaitForTablesAsync("R&D");
        await webView.ClickTableAsync("R&D");
        await webView.WaitForSelectedTablesAsync(2);
        await webView.ChangeExportOptionAsync("delimiter", "{custom}");
        await webView.PasteAsync(DelimiterBox, "|");
        await ExportAsync(webView);

        var result = await webView.ReadTextAsync(ResultPage);
        Assert.StartsWith("2/2 tables were exported successfully.", result);
        Assert.Matches(@"R&D\s*1\s*Sales\s*2\s*Done$", result);
        Assert.Equal(["Sales.csv", "R&D.csv"], _filePicker.FileNames);
        Assert.Equal(["R&D.csv", "Sales.csv"], _folder.GetFileNames());
        Assert.Equal(
            "Amount|Order Date\r\n1|2024-01-02 00:00:00.000\r\n",
            _folder.ReadFile("R&D.csv"));
        await webView.ClickAsync(OpenFolderLink);
        await Wait.UntilAsync(() => _folderLauncher.Paths.Count == 1);
        Assert.Equal([_folder.Path], _folderLauncher.Paths);

        await webView.ClickAsync($"{ResultPage} .dismiss");

        await webView.WaitForRemovalAsync(ResultPage);
        await webView.WaitForSelectedTablesAsync(2);
    });

    [Theory]
    [InlineData("delimiter", ",", "Amount,Order Date\r\n")]
    [InlineData("delimiter", ";", "Amount;Order Date\r\n")]
    [InlineData("delimiter", "{tab}", "Amount\tOrder Date\r\n")]
    [InlineData("encoding", "utf16", "\uFEFFAmount")]
    public Task Export_FollowsOptions(string option, string value, string start) => RunAsync(async webView =>
    {
        await webView.ClickTableAsync("Sales");
        await webView.ChangeExportOptionAsync(option, value);
        // The options stay after a sync, which clears the selection.
        await webView.SyncExportDataAsync();
        await webView.ClickTableAsync("Sales");
        await ExportAsync(webView);
        await webView.WaitForElementAsync(ResultPage);

        var encoding = option == "encoding" ? System.Text.Encoding.Unicode : System.Text.Encoding.UTF8;
        var bytes = File.ReadAllBytes(Path.Combine(_folder.Path, "Sales.csv"));
        Assert.StartsWith(start, encoding.GetString(bytes), StringComparison.Ordinal);
    });

    [Fact]
    public Task Export_UsesListSeparatorIfCustomDelimiterIsEmpty() => RunAsync(async webView =>
    {
        await webView.ClickTableAsync("Sales");
        await webView.ChangeExportOptionAsync("delimiter", "{custom}");
        await ExportAsync(webView);
        await webView.WaitForElementAsync(ResultPage);

        var separator = CultureInfo.CurrentCulture.TextInfo.ListSeparator;
        Assert.StartsWith($"Amount{separator}Order Date\r\n", _folder.ReadFile("Sales.csv"));
    });

    [Fact]
    public Task Export_QuotesTextIfAsked() => RunAsync(async webView =>
    {
        await webView.ClickTableAsync("Sales");
        await webView.ClickAsync($"{Page} #quotestringfields input");
        await ExportAsync(webView);
        await webView.WaitForElementAsync(ResultPage);

        Assert.StartsWith("\"Amount\"", _folder.ReadFile("Sales.csv"));
    });

    [Fact]
    public Task CustomDelimiter_RefusesCharactersThatCannotSeparateFields() => RunAsync(async webView =>
    {
        await webView.ChangeExportOptionAsync("delimiter", "{custom}");
        await webView.PasteAsync(DelimiterBox, "|");

        foreach (var text in new[] { "\"", "\\", " ", "\t" })
        {
            await webView.PasteAsync(DelimiterBox, text);
            Assert.Equal("|", await webView.EvaluateAsync($"document.querySelector('{DelimiterBox}').value"));
        }
    });

    [Fact]
    public Task Export_ReturnsToPageWhenUserCancelsDialog() => RunAsync(async webView =>
    {
        await webView.ClickTableAsync("Sales");
        await webView.ChangeExportOptionAsync("delimiter", ";");
        _filePicker.Close(null);
        await webView.ClickAsync(ExportSelected);
        await _filePicker.Opened.WithTimeout();

        await webView.WaitForRemovalAsync(ProgressPage);
        await webView.WaitForSelectedTablesAsync(1);
        Assert.Equal(";", await webView.ReadExportOptionAsync("delimiter"));
        Assert.False(await webView.ExistsAsync(ErrorPage));
    });

    [Fact]
    public Task Export_NamesTableThatIsGone() => RunAsync(async webView =>
    {
        await webView.ClickTableAsync("Sales");
        // The user renames the table after Bravo has read the model.
        _engineClient.Tables = [SampleTable.Create("Orders", rowCount: 1)];

        await webView.ClickAsync(ExportSelected);

        Assert.EndsWith(
            "Synchronize, and then try again.",
            (await webView.ReadTextAsync($"{ErrorPage} .message"))?.Trim());
        Assert.Equal("'Sales'", await webView.ReadTextAsync($"{ErrorPage} .details-text"));
        Assert.Equal(0, _filePicker.Count);
    });

    [Fact]
    public Task Export_ShowsProgress() => RunAsync(async webView =>
    {
        _engineClient.SlowTables = ["R&D"];
        await webView.ClickTableAsync("R&D");
        await ExportAsync(webView);

        await WaitForProgressAsync(webView, "Exporting R&D...");
        // The bar follows the rows, and this table has only one.
        Assert.True(await webView.ExistsAsync(".loader-container .loader.p100"));
        await webView.ClickAsync("#item-AnalyzeModel");
        await webView.WaitForElementAsync(".sheet:not([hidden]) .analyze-model .tabulator-row");
        _engineClient.SlowTables = [];
        await webView.ClickAsync("#item-ExportData");

        await webView.WaitForElementAsync(ResultPage);
    });

    [Fact]
    public Task Export_LeavesProgressAloneDuringDirectQueryTable() => RunAsync(async webView =>
    {
        _engineClient.SlowTables = ["Remote"];
        await webView.ClickTableAsync("Remote");
        await webView.ClickTableAsync("Sales");
        await ExportAsync(webView);

        await WaitForProgressAsync(webView, "Exporting Remote...");
        Assert.True(await webView.ExistsAsync(".loader-container .loader.p5"));
        Assert.False(await webView.ExistsAsync(".loader-container .loader.p12"));
    });

    [Fact]
    public Task Export_ShowsWhichTableFailed() => RunAsync(async webView =>
    {
        var cause = new InvalidOperationException("The source doesn't answer.");
        _engineClient.QueryFailures = new Dictionary<string, Error>
        {
            ["Sales"] = DesktopReportErrors.QueryFailed("Sales", cause),
        };
        await webView.ClickTableAsync("R&D");
        await webView.ClickTableAsync("Sales");
        await ExportAsync(webView);

        Assert.Contains(
            "Power BI Desktop could not read the data of a table.",
            await webView.ReadTextAsync($"{ErrorPage} .message"));
        Assert.Equal(
            "Table: Sales\nThe source doesn't answer.\n1 of 2 tables was exported before this error. "
                + "The others were not exported.",
            await webView.ReadTextAsync($"{ErrorPage} .details-text"));
        Assert.Equal(["R&D.csv"], _folder.GetFileNames());
        await webView.ClickAsync(BackButton);
        await webView.WaitForRemovalAsync(ErrorPage);
        await webView.WaitForSelectedTablesAsync(2);
    });

    [Fact]
    public Task Export_ShowsWhyFolderCannotBeOpened() => RunAsync(async webView =>
    {
        _folderLauncher.Result = FileErrors.FolderNotFound;
        await webView.ClickTableAsync("Sales");
        await ExportAsync(webView);
        await webView.WaitForElementAsync(ResultPage);
        await webView.ClickAsync(OpenFolderLink);

        Assert.Contains("Path not found", await webView.ReadTextAsync("#dialog-error"));
    });

    [Fact]
    public Task Back_CancelsExport() => RunAsync(async webView =>
    {
        await StartExportAsync(webView);

        await webView.ClickAsync(BackButton);

        await _engineClient.TableReadCanceled.WithTimeout();
        await webView.WaitForRemovalAsync(ProgressPage);
        await webView.WaitForSelectedTablesAsync(1);
        Assert.False(await webView.ExistsAsync(ErrorPage));
        // The user can export again at once.
        _engineClient.SlowTables = [];
        await webView.ClickAsync(ExportSelected);
        await webView.WaitForElementAsync(ResultPage);
        Assert.Equal(["Sales.csv"], _folder.GetFileNames());
    });

    [Fact]
    public Task Back_LeavesOtherExportsAlone() => RunAsync(async webView =>
    {
        await StartExportAsync(webView);
        _instanceDiscovery.Instances = [s_sales, s_budget];
        await webView.OpenReportAsync("Budget");
        // The new tab opens on the same page.
        await webView.WaitUntilAsync("document.querySelectorAll('.export-data .tabulator').length === 2");
        await webView.WaitForTablesAsync(AllTables);
        await webView.ClickTableAsync("R&D");
        await webView.ClickAsync(ExportSelected);
        await webView.WaitUntilAsync($"document.querySelectorAll('{ProgressPage}').length === 2");
        await Wait.UntilAsync(() => _folder.GetFileNames().Length == 2);

        await webView.ClickAsync(BackButton);

        await _engineClient.TableReadCanceled.WithTimeout();
        await webView.WaitUntilAsync($"document.querySelectorAll('{ProgressPage}').length === 1");
        _engineClient.SlowTables = [];
        await Wait.UntilAsync(() => _folder.GetFileNames() is ["Sales.csv"]);
    });

    [Fact]
    public Task CloseTab_CancelsExport() => RunAsync(async webView =>
    {
        await StartExportAsync(webView);

        await webView.CloseTabAsync();

        await _engineClient.TableReadCanceled.WithTimeout();
        await Wait.UntilAsync(() => _folder.GetFileNames().Length == 0);
    });

    [Fact]
    public Task CloseWindow_CancelsExport() => RunAsync(async webView =>
    {
        await StartExportAsync(webView);

        webView.FindForm()!.Close();

        await _engineClient.TableReadCanceled.WithTimeout();
        await Wait.UntilAsync(() => _folder.GetFileNames().Length == 0);
    });

    [Fact]
    public Task ClosedReport_DisablesButton() => RunAsync(async webView =>
    {
        await webView.ClickTableAsync("Sales");
        await webView.WaitForSelectedTablesAsync(1);

        _instanceDiscovery.Instances = [];

        await webView.WaitForClosedReportAsync();
        await webView.WaitForElementAsync($"{ExportSelected}[disabled]");
        Assert.False(await webView.ExistsAsync(HeaderCheckbox));
    });

    /// <summary>
    /// Creates a model with a table of each kind. VertiPaq Analyzer doesn't know the number of rows of a DirectQuery
    /// table, such as "Remote".
    /// </summary>
    private static Model CreateModel()
    {
        var model = SampleDaxModel.Create();
        var sales = model.Tables[0];
        sales.RowsCount = 2;
        sales.IsDateTable = true;
        AddTable(model, "R&D", rowCount: 1).IsHidden = true;
        AddTable(model, "Remote", rowCount: 0);
        AddTable(model, "Only measures", rowCount: 0).Columns.Clear();
        AddTable(model, "Broken", rowCount: 1).Columns[0].State = "SemanticError";

        return model;
    }

    private static Table AddTable(Model model, string name, long rowCount)
    {
        var table = new Table(model)
        {
            TableName = new DaxName(name),
            RowsCount = rowCount,
        };
        table.Columns.Add(new Column(table)
        {
            ColumnName = new DaxName("Amount"),
            DataType = "Decimal",
            State = "Ready",
        });
        model.Tables.Add(table);

        return table;
    }

    private static Task WaitForProgressAsync(WebViewControl webView, string text)
    {
        return webView.WaitUntilAsync($"document.querySelector('{ProgressPage}')?.innerText === '{text}'");
    }

    /// <summary>
    /// Clicks "Export Selected" and picks the folder.
    /// </summary>
    private Task ExportAsync(WebViewControl webView)
    {
        _filePicker.Close(_folder.Path);

        return webView.ClickAsync(ExportSelected);
    }

    private Task RunAsync(Func<WebViewControl, Task> test) => UIThread.RunAsync(async () =>
    {
        using var window = _fixture.CreateWindow();
        var webView = await window.ShowHomePageAsync();
        await webView.OpenExportDataAsync("Sales", AllTables);

        await test(webView);
    });

    /// <summary>
    /// Leaves the engine in the middle of the table "Sales".
    /// </summary>
    private async Task StartExportAsync(WebViewControl webView)
    {
        _engineClient.SlowTables = ["Sales", "R&D"];
        await webView.ClickTableAsync("Sales");
        await ExportAsync(webView);
        await _engineClient.TableReadStarted.WithTimeout();
        await WaitForProgressAsync(webView, "Exporting Sales...");
        Assert.Single(_folder.GetFileNames());
    }
}
