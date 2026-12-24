using System;
using System.IO;
using System.IO.Compression;
using System.IO.Packaging;
using System.Linq;
using System.Text;
using System.Xml;
using Bravo.Core.Features.AnalyzeModel;
using Bravo.Core.Features.AnalyzeModel.DataModel;
using Bravo.Tests.Shared;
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
        { CreatePackage("/DaxModel.json", "{ \"Tables\": [{}] }"), typeof(InvalidDataException) },
    };

    [Fact]
    public void Read_ReturnsModelInFile()
    {
        using var stream = new MemoryStream(SampleVpaxFile.Create());

        var result = VpaxFile.Read(stream);

        Assert.True(result.IsSuccess);
        var table = Assert.Single(result.Value.Tables);
        Assert.Equal("Sales", table.Name);
        Assert.Equal(1000, table.RowCount);
        Assert.Equal(["Amount", "Order Date"], table.Columns.Select(column => column.Name));
        Assert.Equal([DataType.Decimal, DataType.DateTime], table.Columns.Select(column => column.DataType));
        Assert.Equal([true, false], table.Columns.Select(column => column.IsReferenced));
    }

    [Theory]
    [MemberData(nameof(InvalidFiles))]
    public void Read_ReturnsErrorForInvalidFile(byte[] content, Type innerExceptionType)
    {
        using var stream = new MemoryStream(content);

        var result = VpaxFile.Read(stream);

        Assert.Equal("analyze-model/invalid-vpax-file", result.Error?.Code);
        Assert.IsAssignableFrom(innerExceptionType, result.Error?.Exception);
    }

    [Fact]
    public void Read_ReturnsErrorForPackageWithoutModel()
    {
        using var stream = new MemoryStream(CreatePackage("/Readme.txt", "No model here."));

        var result = VpaxFile.Read(stream);

        Assert.Equal("analyze-model/invalid-vpax-file", result.Error?.Code);
        Assert.IsType<InvalidDataException>(result.Error?.Exception);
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
