using System;
using System.Data;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;
using CsvHelper;
using CsvHelper.Configuration;

namespace Bravo.Core.Features.ExportData;

/// <summary>
/// Writes the rows of a table as CSV, below a header with the names of the columns. Disposing it writes what is left
/// to the stream, and leaves the stream open.
/// </summary>
internal sealed class CsvTableWriter : IDisposable
{
    private readonly string _tableName;
    private readonly CsvWriter _writer;
    private Type[]? _columnTypes;

    public CsvTableWriter(Stream stream, string tableName, CsvOptions options)
    {
        _tableName = tableName;
        var textWriter = new StreamWriter(stream, GetEncoding(options.Encoding), leaveOpen: true);
        _writer = new CsvWriter(textWriter, CreateConfiguration(options));
        // The library's own format depends on the culture.
        _writer.Context.TypeConverterOptionsCache.GetOptions<DateTime>().Formats = ["yyyy-MM-dd HH:mm:ss.fff"];
    }

    public long RowCount { get; private set; }

    public void Dispose()
    {
        _writer.Dispose();
    }

    /// <summary>
    /// Writes the remaining rows of a reader and returns their number.
    /// </summary>
    public int WriteRows(IDataReader reader)
    {
        if (_columnTypes is null)
        {
            _columnTypes = [.. Enumerable.Range(0, reader.FieldCount).Select(reader.GetFieldType)];
            WriteHeader(reader);
        }

        var rowCount = 0;
        while (reader.Read())
        {
            WriteRow(reader, _columnTypes);
            rowCount++;
        }

        RowCount += rowCount;

        return rowCount;
    }

    private static CsvConfiguration CreateConfiguration(CsvOptions options)
    {
        var userCulture = CultureInfo.CurrentCulture;
        // Take only the decimal separator from the user's regional format. In some formats, other programs can't read
        // the dates, the minus sign or NaN.
        var culture = new CultureInfo("en-US", useUserOverride: false);
        culture.NumberFormat.NumberDecimalSeparator = userCulture.NumberFormat.NumberDecimalSeparator;
        var configuration = new CsvConfiguration(culture)
        {
            Delimiter = options.Delimiter?.ToString() ?? userCulture.TextInfo.ListSeparator,
        };
        if (options.QuoteText)
        {
            configuration.ShouldQuote = args =>
                args.FieldType == typeof(string) || ConfigurationFunctions.ShouldQuote(args);
        }

        return configuration;
    }

    private static Encoding GetEncoding(CsvEncoding encoding)
    {
        return encoding switch
        {
            CsvEncoding.Utf8 => new UTF8Encoding(encoderShouldEmitUTF8Identifier: false),
            CsvEncoding.Utf16 => Encoding.Unicode,
            _ => throw new UnreachableException(),
        };
    }

    private void WriteHeader(IDataReader reader)
    {
        for (var index = 0; index < reader.FieldCount; index++)
        {
            // The reader returns names such as Sales[Amount]. Both parts can contain brackets, so go by the length of
            // the table's name instead of looking for a bracket.
            var fullName = reader.GetName(index);
            var columnName = fullName[(_tableName.Length + 1)..^1];
            _writer.WriteField(columnName);
        }

        _writer.NextRecord();
    }

    private void WriteRow(IDataReader reader, Type[] columnTypes)
    {
        for (var index = 0; index < columnTypes.Length; index++)
        {
            var value = reader.GetValue(index);
            if (value is null or DBNull)
            {
                // WriteField would treat a missing value as text, whatever the type of the column.
                _writer.WriteConvertedField("", columnTypes[index]);
            }
            else
            {
                _writer.WriteField(value);
            }
        }

        _writer.NextRecord();
    }
}
