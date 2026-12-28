using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using LargeXlsx;

namespace Bravo.Core.Features.ExportData;

/// <summary>
/// Writes a sheet that lists the exported tables, and says which ones are incomplete and why. It's always in English.
/// </summary>
internal static class ExcelSummaryWriter
{
    public const string SheetName = "Bravo Export Summary";

    private static readonly string[] s_columnNames = ["Worksheet", "Table", "Rows", "Status"];

    /// <summary>
    /// Writes the summary. The tables must be in the same order as the sheets.
    /// </summary>
    public static void Write(XlsxWriter writer, IReadOnlyList<TableSheet> sheets, ExportedTable[] tables)
    {
        writer.BeginWorksheet(SheetName);
        writer.BeginRow().Write("Exported with Bravo for Power BI", ExcelStyles.Bold);
        writer.BeginRow().Write($"Version {ThisAssembly.NuGetPackageVersion}", ExcelStyles.Bold);
        writer.SkipRows(1);
        writer.BeginRow();
        writer.SetAutoFilter(writer.CurrentRowNumber, fromColumn: 1, tables.Length + 1, s_columnNames.Length);
        foreach (var columnName in s_columnNames)
        {
            writer.Write(columnName, ExcelStyles.Header);
        }

        foreach (var (sheet, table) in sheets.Zip(tables))
        {
            var isTruncated = table.RowsTruncated || table.TextTruncated;
            writer.BeginRow()
                .Write(sheet.SheetName)
                .Write(sheet.TableName)
                .Write((decimal)table.RowCount)
                .Write(GetStatus(table), isTruncated ? ExcelStyles.Truncated : XlsxStyle.Default);
        }
    }

    private static string GetStatus(ExportedTable table)
    {
        var culture = CultureInfo.InvariantCulture;
        var rows = string.Create(culture, $"only the first {table.RowCount:N0} rows were exported");
        var text = string.Create(culture, $"some text was cut to {ExcelTableWriter.MaxTextLength:N0} characters");

        return (table.RowsTruncated, table.TextTruncated) switch
        {
            (false, false) => "Completed",
            (true, false) => $"Truncated: {rows}",
            (false, true) => $"Truncated: {text}",
            (true, true) => $"Truncated: {rows}, and {text}",
        };
    }
}
