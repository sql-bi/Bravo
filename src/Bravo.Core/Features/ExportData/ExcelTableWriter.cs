using System;
using System.Data;
using System.Globalization;
using System.Linq;
using LargeXlsx;

namespace Bravo.Core.Features.ExportData;

/// <summary>
/// Writes the rows of a table to a new sheet of a workbook, below a header with the names of the columns.
/// </summary>
internal sealed class ExcelTableWriter(XlsxWriter writer, TableSheet sheet)
{
    // Excel refuses to open a workbook that has a longer text, and keeps only 15 digits of a number:
    // https://support.microsoft.com/en-us/excel/excel-specifications-and-limits
    public const int MaxTextLength = 32_767;
    private const long MaxWholeNumber = 999_999_999_999_999;

    // Excel shows a whole number in full only up to 11 digits, unless the cell has a format.
    private const long MaxUnformattedWholeNumber = 99_999_999_999;

    // The width has to be written before the rows. Without it, Excel shows a long number or a date as ########.
    private const double DateColumnWidth = 20;
    private const double WholeNumberColumnWidth = 17;

    // The earliest date that Excel supports.
    private static readonly DateTime s_firstDate = new(1900, 1, 1);
    // Power BI stores a time without a date as a time on this day.
    private static readonly DateTime s_timeOnlyDate = new(1899, 12, 30);
    // Unlike the invariant culture, this one writes infinity as ∞, as in the CSV files.
    private static readonly CultureInfo s_culture = new("en-US", useUserOverride: false);

    private readonly TableSheet _sheet = sheet;
    private readonly XlsxWriter _writer = writer;
    private int _columnCount;
    private int _rowCount;

    /// <summary>
    /// Gets a value indicating whether any text was too long for a cell and has been cut.
    /// </summary>
    public bool TextTruncated { get; private set; }

    /// <summary>
    /// Writes the remaining rows of a reader and returns their number.
    /// </summary>
    public int WriteRows(IDataReader reader)
    {
        if (_columnCount == 0)
        {
            _columnCount = reader.FieldCount;
            BeginSheet(reader);
        }

        var rowCount = 0;
        while (reader.Read())
        {
            WriteRow(reader);
            rowCount++;
        }

        _rowCount += rowCount;
        if (_rowCount > 0)
        {
            // The library writes the filter when the sheet ends, so the last call counts.
            _writer.SetAutoFilter(fromRow: 1, fromColumn: 1, rowCount: _rowCount + 1, _columnCount);
        }

        return rowCount;
    }

    private static string GetText(object value)
    {
        return value switch
        {
            byte[] bytes => $"0x{Convert.ToHexString(bytes)}",
            DateTime date => date.ToString(CsvTableWriter.DateFormat, CultureInfo.InvariantCulture),
            // This returns a text as it is.
            _ => Convert.ToString(value, s_culture)!,
        };
    }

    private static XlsxColumn CreateColumn(Type type)
    {
        if (type == typeof(DateTime))
        {
            return XlsxColumn.Formatted(DateColumnWidth);
        }

        return type == typeof(long) ? XlsxColumn.Formatted(WholeNumberColumnWidth) : XlsxColumn.Unformatted();
    }

    private void BeginSheet(IDataReader reader)
    {
        var columns = reader.GetColumnTypes().Select(CreateColumn);
        _writer.BeginWorksheet(_sheet.SheetName, splitRow: 1, columns: columns);
        _writer.BeginRow();
        foreach (var columnName in reader.GetColumnNames(_sheet.TableName))
        {
            _writer.Write(columnName, ExcelStyles.Header);
        }
    }

    private void WriteRow(IDataReader reader)
    {
        _writer.BeginRow();
        for (var index = 0; index < _columnCount; index++)
        {
            WriteValue(reader.GetValue(index));
        }
    }

    /// <summary>
    /// Writes a number or a date that Excel can calculate with. Any other value becomes text.
    /// </summary>
    private void WriteValue(object? value)
    {
        switch (value)
        {
            case null or DBNull:
                _writer.Write();
                break;
            case long number and >= -MaxWholeNumber and <= MaxWholeNumber:
                WriteWholeNumber(number);
                break;
            case double number when double.IsFinite(number):
                _writer.Write(number);
                break;
            case decimal number:
                _writer.Write(number);
                break;
            case DateTime date when date.Date == s_timeOnlyDate:
                _writer.Write(date.TimeOfDay.TotalDays, ExcelStyles.Time);
                break;
            case DateTime date when date >= s_firstDate:
                _writer.Write(date, ExcelStyles.Date);
                break;
            default:
                WriteText(GetText(value));
                break;
        }
    }

    private void WriteText(string text)
    {
        TextTruncated |= text.Length > MaxTextLength;
        _writer.Write(text.Truncate(MaxTextLength));
    }

    private void WriteWholeNumber(long number)
    {
        var needsFormat = number is < -MaxUnformattedWholeNumber or > MaxUnformattedWholeNumber;
        // The library has no method for a long.
        _writer.Write((decimal)number, needsFormat ? ExcelStyles.LongNumber : XlsxStyle.Default);
    }
}
