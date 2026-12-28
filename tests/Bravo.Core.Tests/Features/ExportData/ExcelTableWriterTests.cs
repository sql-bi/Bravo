using System;
using System.Collections.Generic;
using System.Data;
using System.Globalization;
using System.IO;
using System.Linq;
using Bravo.Core.Features.ExportData;
using Bravo.Tests.Shared;
using LargeXlsx;
using Xunit;

namespace Bravo.Core.Tests.Features.ExportData;

public sealed class ExcelTableWriterTests : IDisposable
{
    private const string DateFormat = "yyyy-mm-dd hh:mm:ss";
    private const string General = "0";
    private const string TimeFormat = "hh:mm:ss";
    private const string WholeNumberFormat = "1";

    private readonly CultureInfo _culture = CultureInfo.CurrentCulture;

    public static TheoryData<DateTime, string, string> Dates => new()
    {
        { new DateTime(2024, 1, 2, 13, 4, 5), "number 45293.54450231481", DateFormat },
        { new DateTime(1900, 3, 1), "number 61", DateFormat },
        { new DateTime(1900, 2, 28), "number 59", DateFormat },
        { new DateTime(1900, 1, 1), "number 1", DateFormat },
        { new DateTime(1899, 12, 31), "text 1899-12-31 00:00:00.000", General },
        { new DateTime(1899, 12, 30, 10, 30, 0), "number 0.4375", TimeFormat },
        { new DateTime(1899, 12, 30), "number 0", TimeFormat },
        { new DateTime(1850, 6, 15, 8, 0, 0), "text 1850-06-15 08:00:00.000", General },
    };

    public void Dispose()
    {
        CultureInfo.CurrentCulture = _culture;
    }

    [Theory]
    [InlineData("number 7", General, 7L)]
    [InlineData("number 2147483648", General, 2147483648L)]
    [InlineData("number 99999999999", General, 99999999999L)]
    [InlineData("number 100000000000", WholeNumberFormat, 100000000000L)]
    [InlineData("number 999999999999999", WholeNumberFormat, 999999999999999L)]
    [InlineData("number -999999999999999", WholeNumberFormat, -999999999999999L)]
    [InlineData("text 1000000000000000", General, 1000000000000000L)]
    [InlineData("text -9223372036854775808", General, long.MinValue)]
    [InlineData("number 1234.5", General, 1234.5)]
    [InlineData("number 1E+21", General, 1e21)]
    [InlineData("text NaN", General, double.NaN)]
    [InlineData("text ∞", General, double.PositiveInfinity)]
    [InlineData("text -∞", General, double.NegativeInfinity)]
    [InlineData("text True", General, true)]
    [InlineData("text False", General, false)]
    [InlineData("text 0x0102FF", General, new byte[] { 1, 2, 255 })]
    [InlineData("text ", General, "")]
    [InlineData("text =1+1", General, "=1+1")]
    [InlineData("text  a\n<&>\t", General, " a\n<&>\t")]
    [InlineData("text _x0041_\u0001", General, "_x0041_\u0001")]
    public void WriteRows_WritesValueThatExcelCanUse(string cell, string format, object value)
    {
        // Its regional format has another decimal separator and another text for NaN.
        CultureInfo.CurrentCulture = new CultureInfo("ru-RU");

        var sheet = Write(value);

        Assert.Equal([cell], sheet.Rows[1]);
        Assert.Equal(format, sheet.GetNumberFormat("A2"));
    }

    [Theory]
    [MemberData(nameof(Dates))]
    public void WriteRows_WritesDateAsNumberOrText(DateTime date, string cell, string format)
    {
        var sheet = Write(date);

        Assert.Equal([cell], sheet.Rows[1]);
        Assert.Equal(format, sheet.GetNumberFormat("A2"));
    }

    [Fact]
    public void WriteRows_KeepsAllDigitsOfDecimalNumber()
    {
        Assert.Equal(["number 123456789012.3456"], Write(123456789012.3456m).Rows[1]);
    }

    [Theory]
    [InlineData(typeof(string))]
    [InlineData(typeof(long))]
    [InlineData(typeof(DateTime))]
    public void WriteRows_LeavesCellEmptyForBlank(Type type)
    {
        var table = CreateTable(("Sales[Value]", type));
        table.Rows.Add(DBNull.Value);

        Assert.Equal(["blank"], Write(table).Sheet.Rows[1]);
    }

    [Fact]
    public void WriteRows_WritesHeaderThatStaysInView()
    {
        // The names of the table and of the column can have brackets.
        var table = CreateTable(("A[1][Id]", typeof(long)), ("A[1][With ] bracket]", typeof(string)));
        table.TableName = "A[1]";

        var sheet = Write(table).Sheet;

        Assert.Equal(["text Id", "text With ] bracket"], Assert.Single(sheet.Rows));
        Assert.Equal("FF004586", sheet.GetFill("B1"));
        Assert.Equal("FFFFFFFF bold", sheet.GetFont("B1"));
        Assert.Equal(1, sheet.FrozenRowCount);
        Assert.Null(sheet.Filter);
    }

    [Fact]
    public void WriteRows_FiltersAllRowsOfAllBatches()
    {
        var table = SampleTable.Create("Sales", rowCount: 3);

        var sheet = Write(table, batchCount: 2).Sheet;

        Assert.Equal("A1:B7", sheet.Filter);
        Assert.Equal(7, sheet.Rows.Count);
    }

    [Fact]
    public void WriteRows_MakesColumnsWideEnough()
    {
        var table = CreateTable(
            ("Sales[Date]", typeof(DateTime)),
            ("Sales[Id]", typeof(long)),
            ("Sales[Name]", typeof(string)));

        var sheet = Write(table).Sheet;

        Assert.Equal(20, sheet.GetColumnWidth(1));
        Assert.Equal(17, sheet.GetColumnWidth(2));
        Assert.Null(sheet.GetColumnWidth(3));
    }

    [Theory]
    [InlineData(32_767, "", false)]
    [InlineData(32_767, "b", true)]
    [InlineData(32_766, "😀", true)] // Its two halves would be the last character and the one after it
    public void WriteRows_CutsTextThatIsTooLong(int length, string rest, bool isTruncated)
    {
        var text = new string('a', length);

        var (sheet, writer) = Write(CreateTable(text + rest));

        Assert.Equal([$"text {text}"], sheet.Rows[1]);
        Assert.Equal(isTruncated, writer.TextTruncated);
    }

    private static DataTable CreateTable(params (string Name, Type Type)[] columns)
    {
        var table = new DataTable("Sales");
        foreach (var (name, type) in columns)
        {
            table.Columns.Add(name, type);
        }

        return table;
    }

    private static DataTable CreateTable(object value)
    {
        var table = CreateTable(("Sales[Value]", value.GetType()));
        table.Rows.Add(value);

        return table;
    }

    private static SavedWorkbook.Sheet Write(object value)
    {
        return Write(CreateTable(value)).Sheet;
    }

    /// <summary>
    /// Writes a table to a workbook, as many times as the given number of batches.
    /// </summary>
    private static (SavedWorkbook.Sheet Sheet, ExcelTableWriter Writer) Write(DataTable table, int batchCount = 1)
    {
        using var stream = new MemoryStream();
        ExcelTableWriter tableWriter;
        using (var writer = new XlsxWriter(stream))
        {
            tableWriter = new ExcelTableWriter(writer, new TableSheet(table.TableName, "Sales"));
            for (var number = 1; number <= batchCount; number++)
            {
                using var reader = table.CreateDataReader();
                Assert.Equal(table.Rows.Count, tableWriter.WriteRows(reader));
            }
        }

        return (Assert.Single(new SavedWorkbook(stream).Sheets), tableWriter);
    }
}
