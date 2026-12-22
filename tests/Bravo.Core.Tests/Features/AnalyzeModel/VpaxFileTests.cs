using System;
using System.IO;
using System.IO.Compression;
using System.IO.Packaging;
using System.Text;
using System.Xml;
using Bravo.Core.Features.AnalyzeModel;
using Bravo.Core.Features.AnalyzeModel.DataModel;
using Dax.Metadata;
using Xunit;

namespace Bravo.Core.Tests.Features.AnalyzeModel;

public sealed class VpaxFileTests
{
    // The name of a part must start with a slash.
    private const string InvalidPartName =
        """
        <Types xmlns="http://schemas.openxmlformats.org/package/2006/content-types">
          <Override PartName="DaxModel.json" ContentType="application/json" />
        </Types>
        """;

    public static TheoryData<byte[], Type> InvalidFiles => new()
    {
        { [], typeof(FileFormatException) },
        { Encoding.UTF8.GetBytes("This isn't a VPAX file."), typeof(FileFormatException) },
        { CreateZipFile("[Content_Types].xml", "<Types"), typeof(XmlException) },
        { CreateZipFile("[Content_Types].xml", InvalidPartName), typeof(ArgumentException) },
        { CreateDamagedPackage(), typeof(InvalidDataException) },
        { CreatePackage("/DaxModel.json", "{ \"Tables\": ["), typeof(Newtonsoft.Json.JsonException) },
    };

    [Fact]
    public void Read_ReturnsModelInFile()
    {
        var daxModel = new Dax.Metadata.Model();
        var daxTable = new Dax.Metadata.Table(daxModel)
        {
            TableName = new DaxName("Sales"),
            RowsCount = 1000,
        };
        daxTable.Columns.Add(new Dax.Metadata.Column(daxTable)
        {
            ColumnName = new DaxName("Amount"),
            DataType = "Decimal",
            ColumnCardinality = 500,
            DictionarySize = 4000,
            IsReferenced = true,
        });
        daxModel.Tables.Add(daxTable);
        using var file = TemporaryVpaxFile.Create(daxModel);
        using var stream = File.OpenRead(file.Path);

        var model = VpaxFile.Read(stream);

        var table = Assert.Single(model.Tables);
        Assert.Equal("Sales", table.Name);
        Assert.Equal(1000, table.RowCount);
        var column = Assert.Single(table.Columns);
        Assert.Equal("Amount", column.Name);
        Assert.Equal(DataType.Decimal, column.DataType);
        Assert.Equal(500, column.Cardinality);
        Assert.Equal(4000, column.TotalSize);
        Assert.True(column.IsReferenced);
    }

    [Theory]
    [MemberData(nameof(InvalidFiles))]
    public void Read_ThrowsForInvalidFile(byte[] content, Type innerExceptionType)
    {
        using var stream = new MemoryStream(content);

        var exception = Assert.Throws<AnalyzeModelException>(() => VpaxFile.Read(stream));

        Assert.Equal(AnalyzeModelError.InvalidVpaxFile, exception.Error);
        Assert.IsAssignableFrom(innerExceptionType, exception.InnerException);
    }

    [Fact]
    public void Read_ThrowsForPackageWithoutModel()
    {
        using var stream = new MemoryStream(CreatePackage("/Readme.txt", "No model here."));

        var exception = Assert.Throws<AnalyzeModelException>(() => VpaxFile.Read(stream));

        Assert.Equal(AnalyzeModelError.InvalidVpaxFile, exception.Error);
        Assert.Null(exception.InnerException);
    }

    private static byte[] CreateDamagedPackage()
    {
        var package = CreatePackage("/DaxModel.json", "{}");
        // The first byte belongs to the header of the first entry, which the ZIP reader checks when it opens the entry.
        package[0] = 0;

        return package;
    }

    private static byte[] CreatePackage(string partName, string content)
    {
        using var stream = new MemoryStream();
        using (var package = Package.Open(stream, FileMode.Create))
        {
            var part = package.CreatePart(new Uri(partName, UriKind.Relative), "application/json");
            using var partStream = part.GetStream();
            partStream.Write(Encoding.UTF8.GetBytes(content));
        }

        return stream.ToArray();
    }

    /// <summary>
    /// Creates a plain ZIP file rather than a package, so that a test can write a damaged list of parts.
    /// </summary>
    private static byte[] CreateZipFile(string entryName, string content)
    {
        using var stream = new MemoryStream();
        using (var archive = new ZipArchive(stream, ZipArchiveMode.Create))
        {
            using var entryStream = archive.CreateEntry(entryName).Open();
            entryStream.Write(Encoding.UTF8.GetBytes(content));
        }

        return stream.ToArray();
    }
}
