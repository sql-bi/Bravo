using System;
using System.Data;
using System.Globalization;
using System.IO;
using System.Text;
using Bravo.Core.Features.ExportData;
using Xunit;

namespace Bravo.Core.Tests.Features.ExportData;

public sealed class CsvTableWriterTests : IDisposable
{
    private static readonly CsvOptions s_defaultOptions = new(CsvEncoding.Utf8, Delimiter: null, QuoteText: false);

    private readonly CultureInfo _culture = CultureInfo.CurrentCulture;

    public void Dispose()
    {
        CultureInfo.CurrentCulture = _culture;
    }

    [Theory]
    [InlineData("1234567", 1234567L)]
    [InlineData("-7", -7L)]
    [InlineData("1234.5", 1234.5)]
    [InlineData("0.30000000000000004", 0.1 + 0.2)]
    [InlineData("1000000000000000", 1e15)]
    [InlineData("1E+21", 1e21)]
    [InlineData("1.5E-05", 1.5e-5)]
    [InlineData("NaN", double.NaN)]
    [InlineData("∞", double.PositiveInfinity)]
    [InlineData("-∞", double.NegativeInfinity)]
    [InlineData("True", true)]
    [InlineData("False", false)]
    [InlineData("0x0102FF", new byte[] { 1, 2, 255 })]
    [InlineData("=1+1", "=1+1")]
    public void WriteRows_WritesSameTextAsBravo1x(string text, object value)
    {
        CultureInfo.CurrentCulture = new CultureInfo("en-US");

        Assert.Equal($"Value\r\n{text}\r\n", Write(value));
    }

    [Theory]
    [InlineData("en-US", "-1234.5")]
    [InlineData("it-IT", "-1234,5")]
    [InlineData("sv-SE", "-1234,5")] // Its own minus sign is U+2212
    [InlineData("ar-SA", "-1234٫5")] // Its own minus sign comes with an invisible character
    public void WriteRows_TakesOnlyDecimalSeparatorFromRegionalFormat(string culture, string text)
    {
        CultureInfo.CurrentCulture = new CultureInfo(culture);

        Assert.Equal($"Value\r\n{text}\r\n", Write(-1234.5));
        Assert.Equal($"Value\r\n{text}\r\n", Write(-1234.5m));
        Assert.Equal("Value\r\nNaN\r\n", Write(double.NaN));
    }

    [Theory]
    [InlineData("en-US")]
    [InlineData("da-DK")] // Separates the hours from the minutes with a dot
    [InlineData("th-TH")] // Counts the years from another date
    public void WriteRows_AlwaysWritesDatesTheSameWay(string culture)
    {
        CultureInfo.CurrentCulture = new CultureInfo(culture);

        Assert.Equal("Value\r\n2024-01-02 13:04:05.678\r\n", Write(new DateTime(2024, 1, 2, 13, 4, 5, 678)));
        Assert.Equal("Value\r\n2024-12-31 00:00:00.000\r\n", Write(new DateTime(2024, 12, 31)));
    }

    [Theory]
    [InlineData("a,b", "\"a,b\"")]
    [InlineData("a\"b", "\"a\"\"b\"")]
    [InlineData("a\r\nb", "\"a\r\nb\"")]
    [InlineData("a\nb", "\"a\nb\"")]
    [InlineData(" a", "\" a\"")]
    [InlineData("a ", "\"a \"")]
    [InlineData("a;b", "a;b")]
    [InlineData("", "")]
    public void WriteRows_QuotesOnlyFieldsThatNeedIt(string value, string text)
    {
        var options = s_defaultOptions with
        {
            Delimiter = ',',
        };

        Assert.Equal($"Value\r\n{text}\r\n", Write(value, options));
    }

    [Fact]
    public void WriteRows_QuotesTextAndHeadersIfAsked()
    {
        using var table = CreateTable(("Id", typeof(long)), ("Name", typeof(string)));
        table.Rows.Add(1L, "One");
        table.Rows.Add(DBNull.Value, DBNull.Value);
        table.Rows.Add(2L, "");
        var options = new CsvOptions(CsvEncoding.Utf8, Delimiter: ';', QuoteText: true);

        Assert.Equal("\"Id\";\"Name\"\r\n1;\"One\"\r\n;\"\"\r\n2;\"\"\r\n", Write(table, options));
    }

    [Theory]
    [InlineData("en-US", "Id,Amount\r\n1,1.5\r\n")]
    [InlineData("it-IT", "Id;Amount\r\n1;1,5\r\n")]
    public void WriteRows_UsesListSeparatorOfRegionalFormat(string culture, string text)
    {
        CultureInfo.CurrentCulture = new CultureInfo(culture);
        using var table = CreateTable(("Id", typeof(long)), ("Amount", typeof(double)));
        table.Rows.Add(1L, 1.5);

        Assert.Equal(text, Write(table, s_defaultOptions));
    }

    [Fact]
    public void WriteRows_QuotesNumbersIfTheirSeparatorIsTheDelimiter()
    {
        CultureInfo.CurrentCulture = new CultureInfo("it-IT");
        var options = s_defaultOptions with
        {
            Delimiter = ',',
        };

        Assert.Equal("Value\r\n\"1234,5\"\r\n", Write(1234.5, options));
    }

    [Fact]
    public void WriteRows_WritesEmptyLineForBlankInOnlyColumn()
    {
        Assert.Equal("Value\r\n\r\n", Write(DBNull.Value));
    }

    [Fact]
    public void WriteRows_WritesHeaderOnceForAllBatches()
    {
        using var table = CreateTable(("Id", typeof(long)));
        table.Rows.Add(1L);
        using var stream = new MemoryStream();
        using (var writer = new CsvTableWriter(stream, "Sales", s_defaultOptions))
        {
            Assert.Equal(1, writer.WriteRows(table.CreateDataReader()));
            Assert.Equal(1, writer.WriteRows(table.CreateDataReader()));
            Assert.Equal(2, writer.RowCount);
        }

        Assert.Equal("Id\r\n1\r\n1\r\n", Encoding.UTF8.GetString(stream.ToArray()));
    }

    [Fact]
    public void WriteRows_WritesOnlyHeaderForEmptyTable()
    {
        using var table = CreateTable(("Id", typeof(long)), ("With ] bracket", typeof(long)), ("[Both]", typeof(long)));

        var options = s_defaultOptions with
        {
            Delimiter = '\t',
        };

        Assert.Equal("Id\tWith ] bracket\t[Both]\r\n", Write(table, options));
    }

    [Fact]
    public void WriteRows_KeepsBracketsInTableNameOutOfHeader()
    {
        using var table = new DataTable("A[1]");
        table.Columns.Add("A[1][Id]", typeof(long));

        Assert.Equal("Id\r\n", Write(table, s_defaultOptions));
    }

    [Theory]
    [InlineData(CsvEncoding.Utf8, new byte[] { 0x49, 0x64, 0x0D, 0x0A, 0xC3, 0xA8, 0x0D, 0x0A })]
    [InlineData(
        CsvEncoding.Utf16,
        new byte[] { 0xFF, 0xFE, 0x49, 0x00, 0x64, 0x00, 0x0D, 0x00, 0x0A, 0x00, 0xE8, 0x00, 0x0D, 0x00, 0x0A, 0x00 })]
    internal void WriteRows_AddsByteOrderMarkOnlyToUtf16(CsvEncoding encoding, byte[] bytes)
    {
        using var table = CreateTable(("Id", typeof(string)));
        table.Rows.Add("è");
        var options = s_defaultOptions with
        {
            Encoding = encoding,
        };

        Assert.Equal(bytes, WriteBytes(table, options));
    }

    private static DataTable CreateTable(params (string Name, Type Type)[] columns)
    {
        var table = new DataTable("Sales");
        foreach (var (name, type) in columns)
        {
            table.Columns.Add($"Sales[{name}]", type);
        }

        return table;
    }

    private static string Write(object value, CsvOptions? options = null)
    {
        using var table = CreateTable(("Value", value is DBNull ? typeof(string) : value.GetType()));
        table.Rows.Add(value);

        return Write(table, options ?? s_defaultOptions);
    }

    private static string Write(DataTable table, CsvOptions options)
    {
        return Encoding.UTF8.GetString(WriteBytes(table, options));
    }

    private static byte[] WriteBytes(DataTable table, CsvOptions options)
    {
        using var stream = new MemoryStream();
        using (var writer = new CsvTableWriter(stream, table.TableName, options))
        {
            writer.WriteRows(table.CreateDataReader());
        }

        return stream.ToArray();
    }
}
