using System.IO;
using Bravo.Core.Features.ExportData;
using Bravo.Tests.Shared;
using LargeXlsx;
using Xunit;

namespace Bravo.Core.Tests.Features.ExportData;

public sealed class ExcelSummaryWriterTests
{
    [Fact]
    public void Write_ListsTables()
    {
        var summary = Write(new ExportedTable("Sales", 2), new ExportedTable("A/B", 1));

        Assert.Equal("Bravo Export Summary", summary.Name);
        Assert.Equal(
            [
                ["text Exported with Bravo for Power BI"],
                [$"text Version {ThisAssembly.NuGetPackageVersion}"],
                ["text Worksheet", "text Table", "text Rows", "text Status"],
                ["text Sheet 1", "text Sales", "number 2", "text Completed"],
                ["text Sheet 2", "text A/B", "number 1", "text Completed"],
            ],
            summary.Rows);
        Assert.Equal("FF000000 bold", summary.GetFont("A1"));
        Assert.Equal("FF004586", summary.GetFill("A4"));
        Assert.Equal("FFFFFFFF bold", summary.GetFont("A4"));
        Assert.Equal("A4:D6", summary.Filter);
    }

    [Theory]
    [InlineData(false, false, "Completed", null)]
    [InlineData(true, false, "Truncated: only the first 1,000,000 rows were exported", "FFFFFF88")]
    [InlineData(false, true, "Truncated: some text was cut to 32,767 characters", "FFFFFF88")]
    [InlineData(
        true,
        true,
        "Truncated: only the first 1,000,000 rows were exported, and some text was cut to 32,767 characters",
        "FFFFFF88")]
    public void Write_SaysWhyTableIsIncomplete(bool rowsTruncated, bool textTruncated, string status, string? fill)
    {
        var table = new ExportedTable("Sales", 1_000_000)
        {
            RowsTruncated = rowsTruncated,
            TextTruncated = textTruncated,
        };

        var summary = Write(table);

        Assert.Equal($"text {status}", summary.Rows[3][3]);
        Assert.Equal(fill, summary.GetFill("D5"));
    }

    private static SavedWorkbook.Sheet Write(params ExportedTable[] tables)
    {
        var sheets = new TableSheet[tables.Length];
        for (var index = 0; index < tables.Length; index++)
        {
            sheets[index] = new TableSheet(tables[index].Name, $"Sheet {index + 1}");
        }

        using var stream = new MemoryStream();
        using (var writer = new XlsxWriter(stream))
        {
            ExcelSummaryWriter.Write(writer, sheets, tables);
        }

        return Assert.Single(new SavedWorkbook(stream).Sheets);
    }
}
