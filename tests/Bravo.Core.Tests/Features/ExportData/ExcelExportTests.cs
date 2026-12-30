using System;
using System.Collections.Generic;
using System.Data;
using System.IO;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Bravo.Core.Features.ExportData;
using Bravo.Core.PowerBI.Desktop;
using Bravo.Tests.Shared;
using Microsoft.AnalysisServices;
using Xunit;

namespace Bravo.Core.Tests.Features.ExportData;

public sealed class ExcelExportTests : IDisposable
{
    private const string OldContent = "The old workbook";
    private const string SummaryName = "Bravo Export Summary";

    private readonly FakeDesktopEngineClient _engineClient = new();
    private readonly TemporaryFolder _folder = new();
    private readonly FakeDesktopInstanceDiscovery _instanceDiscovery =
        new(new DesktopInstance(100, 1000, 50000, "Sales"));

    public ExcelExportTests()
    {
        _engineClient.Tables =
        [
            SampleTable.Create("A/B", rowCount: 1),
            SampleTable.Create("Products", rowCount: 2500),
            SampleTable.Create("Sales", rowCount: 2),
        ];
    }

    private string FilePath => Path.Combine(_folder.Path, "Report.xlsx");

    public void Dispose()
    {
        _folder.Dispose();
    }

    [Fact]
    public async Task RunAsync_WritesSheetForEachTable()
    {
        var tables = await RunAsync(CreateExport(["Products", "A/B"]));

        Assert.Equal([new ExportedTable("Products", 2500), new ExportedTable("A/B", 1)], tables.Value);
        Assert.Equal(["Report.xlsx"], _folder.GetFileNames());
        var sheets = SavedWorkbook.Open(FilePath).Sheets;
        Assert.Equal(["Products", "A_B", SummaryName], sheets.Select(sheet => sheet.Name));
        Assert.Equal(["text Amount", "text Order Date"], sheets[0].Rows[0]);
        Assert.Equal(
            Enumerable.Range(1, 2500).Select(number => $"number {number}"),
            sheets[0].Rows.Skip(1).Select(row => row[0]));
        Assert.Equal(["number 1", "number 45293"], sheets[1].Rows[1]);
    }

    [Fact]
    public async Task RunAsync_LeavesOutSummary()
    {
        await RunAsync(CreateExport(["Sales"], includeSummary: false));

        Assert.Equal(["Sales"], SavedWorkbook.Open(FilePath).Sheets.Select(sheet => sheet.Name));
    }

    [Fact]
    public async Task RunAsync_TruncatesTableWithTooManyRows()
    {
        var tables = await RunAsync(CreateExport(["Products", "Sales"], maxRowCount: 2000));

        Assert.Equal(
            [
                new ExportedTable("Products", 2000)
                {
                    RowsTruncated = true,
                },
                new ExportedTable("Sales", 2),
            ],
            tables.Value);
        var sheets = SavedWorkbook.Open(FilePath).Sheets;
        Assert.Equal(2001, sheets[0].Rows.Count);
        Assert.StartsWith("text Truncated: only the first 2,000 rows", sheets[^1].Rows[3][3]);
    }

    [Fact]
    public async Task RunAsync_CompletesTableWithMaximumRows()
    {
        var tables = await RunAsync(CreateExport(["Sales"], maxRowCount: 2));

        Assert.Equal([new ExportedTable("Sales", 2)], tables.Value);
    }

    [Fact]
    public async Task RunAsync_ReturnsErrorIfRowsCannotBeCounted()
    {
        var cause = new AmoException("The source doesn't answer.");
        _engineClient.RowCountFailure = cause;

        var tables = await RunAsync(CreateExport(["Sales"], maxRowCount: 2));

        Assert.Equal("analysis-services/query-failed", tables.Error?.Code);
        Assert.Empty(_folder.GetFileNames());
    }

    [Fact]
    public async Task RunAsync_SaysThatTextWasCut()
    {
        var table = new DataTable("Notes");
        table.Columns.Add("Notes[Text]");
        table.Rows.Add(new string('a', 40_000));
        table.Rows.Add("b");
        _engineClient.Tables = [table];

        var tables = await RunAsync(CreateExport(["Notes"]));

        var notes = new ExportedTable("Notes", 2)
        {
            TextTruncated = true,
        };
        Assert.Equal([notes], tables.Value);
    }

    [Fact]
    public void MaxRowCount_IsOneMillion()
    {
        var export = new ExcelExport(
            CreateReportProvider(),
            "1000-50000",
            [],
            FilePath,
            overwrite: false,
            includeSummary: true);

        Assert.Equal(1_000_000, export.MaxRowCount);
    }

    [Fact]
    public async Task RunAsync_CreatesFolderThatIsGone()
    {
        var path = Path.Combine(_folder.Path, "Export", "Report.xlsx");

        var tables = await RunAsync(CreateExport(["Sales"], path: path));

        Assert.True(tables.IsSuccess);
        Assert.True(File.Exists(path));
    }

    [Fact]
    public async Task RunAsync_ReplacesOldWorkbook()
    {
        File.WriteAllText(FilePath, OldContent);

        var tables = await RunAsync(CreateExport(["Sales"]));

        Assert.True(tables.IsSuccess);
        Assert.Equal(["Report.xlsx"], _folder.GetFileNames());
        Assert.Equal("Sales", SavedWorkbook.Open(FilePath).Sheets[0].Name);
    }

    [Fact]
    public async Task RunAsync_KeepsOldWorkbookClosedToOtherPrograms()
    {
        Assert.SkipUnless(OperatingSystem.IsWindows(), "Only Windows locks an open file.");
        File.WriteAllText(FilePath, OldContent);
        _engineClient.SlowTables = ["Sales"];
        var export = RunAsync(CreateExport(["Sales"]));
        await WaitForReadAsync();

        Assert.Throws<IOException>(() =>
            File.Open(FilePath, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete));

        _engineClient.SlowTables = [];
        Assert.True((await export).IsSuccess);
    }

    [Fact]
    public async Task RunAsync_ReadsNothingIfOldWorkbookIsOpen()
    {
        Assert.SkipUnless(OperatingSystem.IsWindows(), "Only Windows locks an open file.");
        File.WriteAllText(FilePath, OldContent);
        Error? error;

        using (File.Open(FilePath, FileMode.Open, FileAccess.Read, FileShare.Read))
        {
            error = (await RunAsync(CreateExport(["Sales"]))).Error;
        }

        Assert.Equal("export-data/write-failed", error?.Code);
        Assert.StartsWith("File: Report.xlsx\n", error?.Detail);
        Assert.False(_engineClient.TableReadStarted.IsCompleted);
        AssertOldWorkbookIsUnchanged();
    }

    [Fact]
    public async Task RunAsync_NeverReplacesFileThatAppearedBeforeExport()
    {
        var export = CreateExport(["Sales"]);
        File.WriteAllText(FilePath, OldContent);

        var error = (await RunAsync(export)).Error;

        Assert.Equal("export-data/write-failed", error?.Code);
        Assert.Equal("File: Report.xlsx\nAnother file with this name has appeared in the folder.", error?.Detail);
        Assert.False(_engineClient.TableReadStarted.IsCompleted);
        AssertOldWorkbookIsUnchanged();
    }

    [Fact]
    public async Task RunAsync_NeverReplacesFileThatAppearedDuringExport()
    {
        _engineClient.SlowTables = ["Sales"];
        var export = RunAsync(CreateExport(["Sales"]));
        await WaitForReadAsync();

        File.WriteAllText(FilePath, OldContent);
        _engineClient.SlowTables = [];

        Assert.Equal("export-data/write-failed", (await export).Error?.Code);
        AssertOldWorkbookIsUnchanged();
    }

    [Fact]
    public async Task RunAsync_LeavesNoWorkbookAfterError()
    {
        File.WriteAllText(FilePath, OldContent);
        var cause = new AmoException("The source doesn't answer.");
        _engineClient.QueryFailures = new Dictionary<string, Exception>
        {
            ["Sales"] = cause,
        };

        var tables = await RunAsync(CreateExport(["Products", "Sales"]));

        Assert.Equal("analysis-services/query-failed", tables.Error?.Code);
        Assert.Equal("Table: Sales\nThe source doesn't answer.\nNo tables were exported.", tables.Error?.Detail);
        AssertOldWorkbookIsUnchanged();
    }

    [Fact]
    public async Task RunAsync_LeavesNoWorkbookIfDataIsRefreshed()
    {
        _engineClient.RefreshedTable = "Products";

        var tables = await RunAsync(CreateExport(["Products", "Sales"]));

        Assert.Equal("analysis-services/data-changed", tables.Error?.Code);
        Assert.Equal("Table: Products\nNo tables were exported.", tables.Error?.Detail);
        Assert.Empty(_folder.GetFileNames());
    }

    [Fact]
    public async Task RunAsync_LeavesNoWorkbookIfTableIsGone()
    {
        var export = CreateExport(["Products", "Sales"]);
        _engineClient.Tables = [SampleTable.Create("Products", rowCount: 1)];

        var tables = await RunAsync(export);

        Assert.Equal("export-data/tables-not-found", tables.Error?.Code);
        Assert.Empty(_folder.GetFileNames());
    }

    [Fact]
    public async Task RunAsync_LeavesNoWorkbookWhenCanceled()
    {
        File.WriteAllText(FilePath, OldContent);
        var export = CreateExport(["A/B", "Products"]);
        using var cancellation = new CancellationTokenSource();
        _engineClient.SlowTables = ["Products"];
        var running = export.RunAsync(cancellation.Token);
        while (export.CurrentTable != new ExportedTable("Products", 1000))
        {
            await Task.Delay(TimeSpan.FromMilliseconds(10), TestContext.Current.CancellationToken);
        }

        await cancellation.CancelAsync();

        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => running);
        AssertOldWorkbookIsUnchanged();
    }

    [Fact]
    public async Task RunAsync_LeavesNoWorkbookWhenCanceledAfterLastTable()
    {
        File.WriteAllText(FilePath, OldContent);
        using var cancellation = new CancellationTokenSource();
        _engineClient.OnRefreshCheck = cancellation.Cancel;

        await Assert.ThrowsAnyAsync<OperationCanceledException>(
            () => CreateExport(["Sales"]).RunAsync(cancellation.Token));

        AssertOldWorkbookIsUnchanged();
    }

    [Fact]
    public void ValidatePath_AcceptsNewFileAndFileThatIsClosed()
    {
        Assert.True(ExcelExport.ValidatePath(FilePath).IsSuccess);
        Assert.Empty(_folder.GetFileNames());

        File.WriteAllText(FilePath, OldContent);

        Assert.True(ExcelExport.ValidatePath(FilePath).IsSuccess);
        AssertOldWorkbookIsUnchanged();
    }

    [Fact]
    public void ValidatePath_RefusesNameOfFolder()
    {
        Directory.CreateDirectory(FilePath);

        Assert.Equal("export-data/file-not-replaceable", ExcelExport.ValidatePath(FilePath).Error?.Code);
    }

    [Fact]
    public void ValidatePath_RefusesFileThatIsOpen()
    {
        Assert.SkipUnless(OperatingSystem.IsWindows(), "Only Windows locks an open file.");
        using var file = File.Create(FilePath);

        var result = ExcelExport.ValidatePath(FilePath);

        Assert.Equal("export-data/file-not-replaceable", result.Error?.Code);
        Assert.Contains("being used by another process", result.Error?.Detail);
    }

    private void AssertOldWorkbookIsUnchanged()
    {
        Assert.Equal(["Report.xlsx"], _folder.GetFileNames());
        Assert.Equal(OldContent, _folder.ReadFile("Report.xlsx"));
    }

    /// <summary>
    /// Creates an export. If the workbook exists, the user has agreed to replace it.
    /// </summary>
    private ExcelExport CreateExport(
        string[] tableNames,
        bool includeSummary = true,
        long maxRowCount = 1_000_000,
        string? path = null)
    {
        var filePath = path ?? FilePath;
        var allTableNames = _engineClient.Tables.Select(table => table.TableName).ToArray();
        var sheets = TableSheet.Create(tableNames, allTableNames, includeSummary);

        return new ExcelExport(
            CreateReportProvider(),
            "1000-50000",
            sheets.Value,
            filePath,
            overwrite: File.Exists(filePath),
            includeSummary)
        {
            MaxRowCount = maxRowCount,
        };
    }

    private DesktopReportProvider CreateReportProvider()
    {
        return new DesktopReportProvider(_engineClient, _instanceDiscovery);
    }

    private static Task<Result<ExportedTable[]>> RunAsync(ExcelExport export)
    {
        return export.RunAsync(TestContext.Current.CancellationToken);
    }

    private Task WaitForReadAsync()
    {
        return _engineClient.TableReadStarted.WaitAsync(
            TimeSpan.FromSeconds(10),
            TestContext.Current.CancellationToken);
    }
}
