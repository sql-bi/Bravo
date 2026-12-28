using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Bravo.Core.Features.ExportData;
using Bravo.Core.Files;
using Bravo.Core.PowerBI.Desktop;
using Bravo.Tests.Shared;
using Xunit;

namespace Bravo.Core.Tests.Features.ExportData;

public sealed class CsvExportTests : IDisposable
{
    private readonly FakeDesktopEngineClient _engineClient = new();
    private readonly TemporaryFolder _folder = new();
    private readonly FakeDesktopInstanceDiscovery _instanceDiscovery =
        new(new DesktopInstance(100, 1000, 50000, "Sales"));

    public CsvExportTests()
    {
        _engineClient.Tables =
        [
            SampleTable.Create("Customers", rowCount: 1),
            SampleTable.Create("Products", rowCount: 2500),
            SampleTable.Create("Sales", rowCount: 2),
        ];
    }

    public void Dispose()
    {
        _folder.Dispose();
    }

    [Fact]
    public async Task RunAsync_WritesFileForEachTable()
    {
        var export = CreateExport(["Customers", "Products"]);

        var tables = await RunAsync(export);

        Assert.Equal([new ExportedTable("Customers", 1), new ExportedTable("Products", 2500)], tables.Value);
        Assert.Equal(["Customers.csv", "Products.csv"], _folder.GetFileNames());
        Assert.Equal("Amount;Order Date\r\n1;2024-01-02 00:00:00.000\r\n", _folder.ReadFile("Customers.csv"));
        var lines = File.ReadAllLines(Path.Combine(_folder.Path, "Products.csv"));
        Assert.Equal(Enumerable.Range(1, 2500).Select(number => $"{number}"), lines.Skip(1).Select(GetFirstField));
    }

    [Fact]
    public async Task RunAsync_CreatesFolderThatIsGone()
    {
        var path = Path.Combine(_folder.Path, "Export");

        var tables = await RunAsync(CreateExport(["Sales"], new SaveFolder(path, [])));

        Assert.True(tables.IsSuccess);
        Assert.True(File.Exists(Path.Combine(path, "Sales.csv")));
    }

    [Fact]
    public async Task RunAsync_FailsIfFolderIsDeletedDuringExport()
    {
        var path = Path.Combine(_folder.Path, "Export");
        _engineClient.SlowTables = ["Customers"];
        var running = RunAsync(CreateExport(["Customers", "Sales"], new SaveFolder(path, [])));
        await WaitForReadAsync();

        Directory.Delete(path, recursive: true);
        _engineClient.SlowTables = [];

        Assert.Equal("export-data/write-failed", (await running).Error?.Code);
        Assert.False(Directory.Exists(path));
    }

    [Fact]
    public async Task RunAsync_ReplacesFileThatUserAgreedToReplace()
    {
        Write("Sales.csv", "The old file");

        var tables = await RunAsync(CreateExport(["Sales"], new SaveFolder(_folder.Path, ["Sales.csv"])));

        Assert.True(tables.IsSuccess);
        Assert.StartsWith("Amount;", _folder.ReadFile("Sales.csv"));
    }

    [Fact]
    public async Task RunAsync_NeverReplacesFileThatAppearedLater()
    {
        var export = CreateExport(["Customers", "Sales"]);
        Write("Sales.csv", "Another file");

        var tables = await RunAsync(export);

        Assert.Equal("export-data/write-failed", tables.Error?.Code);
        Assert.Equal(["Customers.csv", "Sales.csv"], _folder.GetFileNames());
        Assert.Equal("Another file", _folder.ReadFile("Sales.csv"));
    }

    [Fact]
    public async Task RunAsync_StopsAtFirstErrorAndSaysHowFarItGot()
    {
        var cause = new InvalidOperationException("The source doesn't answer.");
        _engineClient.QueryFailures = new Dictionary<string, Error>
        {
            ["Products"] = DesktopReportErrors.QueryFailed("Products", cause),
        };
        Write("Products.csv", "The old file");
        Write("Sales.csv", "The old file");
        var folder = new SaveFolder(_folder.Path, ["Products.csv", "Sales.csv"]);

        var tables = await RunAsync(CreateExport(["Customers", "Products", "Sales"], folder));

        Assert.Equal("power-bi/desktop/query-failed", tables.Error?.Code);
        Assert.Equal(
            "Table: Products\nThe source doesn't answer.\n1 of 3 tables was exported before this error. "
                + "The others were not exported.",
            tables.Error?.Detail);
        Assert.Equal(["Customers.csv", "Products.csv", "Sales.csv"], _folder.GetFileNames());
        Assert.Equal("The old file", _folder.ReadFile("Products.csv"));
        Assert.Equal("The old file", _folder.ReadFile("Sales.csv"));
    }

    [Fact]
    public async Task RunAsync_ReadsNothingIfFileCannotBeReplaced()
    {
        Write("Sales.csv", "The old file");
        var export = CreateExport(["Sales"], new SaveFolder(_folder.Path, ["Sales.csv"]));
        Error? error;

        using (File.Open(Path.Combine(_folder.Path, "Sales.csv"), FileMode.Open, FileAccess.Read, FileShare.None))
        {
            error = (await RunAsync(export)).Error;
        }

        Assert.Equal("export-data/write-failed", error?.Code);
        Assert.StartsWith("Table: Sales\nFile: Sales.csv\n", error?.Detail);
        Assert.EndsWith("\nNo tables were exported.", error?.Detail);
        Assert.False(_engineClient.TableReadStarted.IsCompleted);
        Assert.Equal("The old file", _folder.ReadFile("Sales.csv"));
    }

    [Fact]
    public async Task RunAsync_ReturnsErrorIfDataIsRefreshed()
    {
        _engineClient.RefreshedTable = "Customers";

        var tables = await RunAsync(CreateExport(["Customers", "Sales"]));

        Assert.Equal("power-bi/desktop/data-changed", tables.Error?.Code);
        Assert.Equal(
            "Table: Customers\nAll the files were written, but some may contain older data than others.",
            tables.Error?.Detail);
    }

    [Fact]
    public async Task RunAsync_IgnoresRefreshOfOtherTable()
    {
        _engineClient.RefreshedTable = "Products";

        var tables = await RunAsync(CreateExport(["Customers", "Sales"]));

        Assert.True(tables.IsSuccess);
    }

    [Fact]
    public async Task RunAsync_WritesNothingIfTableIsGone()
    {
        var export = CreateExport(["Customers", "Sales"]);
        _engineClient.Tables = [SampleTable.Create("Customers", rowCount: 1)];

        var tables = await RunAsync(export);

        Assert.Equal("export-data/tables-not-found", tables.Error?.Code);
        Assert.Equal("'Sales'", tables.Error?.Detail);
        Assert.Empty(_folder.GetFileNames());
    }

    [Fact]
    public async Task RunAsync_SaysThatReportWasClosed()
    {
        _engineClient.SlowTables = ["Sales"];
        _engineClient.QueryFailures = new Dictionary<string, Error>
        {
            ["Sales"] = DesktopReportErrors.QueryFailed("Sales", new InvalidOperationException("Lost")),
        };
        var export = RunAsync(CreateExport(["Sales"]));
        await WaitForReadAsync();

        _instanceDiscovery.Instances = [];
        _engineClient.SlowTables = [];

        Assert.Equal("power-bi/desktop/report-closed", (await export).Error?.Code);
        Assert.Empty(_folder.GetFileNames());
    }

    [Fact]
    public async Task RunAsync_LeavesNoIncompleteFileWhenCanceled()
    {
        Write("Products.csv", "The old file");
        var export = CreateExport(["Customers", "Products"], new SaveFolder(_folder.Path, ["Products.csv"]));
        using var cancellation = new CancellationTokenSource();
        _engineClient.SlowTables = ["Products"];
        var running = export.RunAsync(CreateReportProvider(), cancellation.Token);
        while (export.CurrentTable != new ExportedTable("Products", 1000))
        {
            await Task.Delay(TimeSpan.FromMilliseconds(10), TestContext.Current.CancellationToken);
        }

        Assert.Contains(_folder.GetFileNames(), name => name.EndsWith(".tmp", StringComparison.Ordinal));

        await cancellation.CancelAsync();

        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => running);
        // The tables that were already exported stay.
        Assert.Equal(["Customers.csv", "Products.csv"], _folder.GetFileNames());
        Assert.Equal("The old file", _folder.ReadFile("Products.csv"));
    }

    private static string GetFirstField(string line)
    {
        return line.Split(';')[0];
    }

    private CsvExport CreateExport(string[] tableNames, SaveFolder? folder = null)
    {
        var files = TableFile.Create(tableNames, [.. _engineClient.Tables.Select(table => table.TableName)]);
        var options = new CsvOptions(CsvEncoding.Utf8, Delimiter: ';', QuoteText: false);

        return new CsvExport("1000-50000", files.Value, folder ?? new SaveFolder(_folder.Path, []), options);
    }

    private DesktopReportProvider CreateReportProvider()
    {
        return new DesktopReportProvider(_engineClient, _instanceDiscovery);
    }

    private Task<Result<ExportedTable[]>> RunAsync(CsvExport export)
    {
        return export.RunAsync(CreateReportProvider(), TestContext.Current.CancellationToken);
    }

    private Task WaitForReadAsync()
    {
        return _engineClient.TableReadStarted.WaitAsync(
            TimeSpan.FromSeconds(10),
            TestContext.Current.CancellationToken);
    }

    private void Write(string fileName, string text)
    {
        File.WriteAllText(Path.Combine(_folder.Path, fileName), text);
    }
}
