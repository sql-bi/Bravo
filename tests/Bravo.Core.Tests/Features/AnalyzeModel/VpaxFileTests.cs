using System;
using System.IO;
using System.IO.Compression;
using System.IO.Packaging;
using System.Linq;
using System.Text;
using System.Threading;
using System.Xml;
using Bravo.Core.Features.AnalyzeModel;
using Bravo.Core.Features.AnalyzeModel.DataModel;
using Bravo.Tests.Shared;
using Dax.Vpax.Obfuscator;
using Dax.Vpax.Obfuscator.Common;
using Dax.Vpax.Tools;
using Xunit;

namespace Bravo.Core.Tests.Features.AnalyzeModel;

public sealed class VpaxFileTests : IDisposable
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

    /// <summary>
    /// Damaged dictionaries and dictionaries of other files, each with the message that the user sees.
    /// </summary>
    public static TheoryData<byte[], string> WrongDictionaries => new()
    {
        {
            SampleVpaxFile.CreateObfuscated().Dictionary,
            "The model has not been obfuscated with the specified dictionary."
        },
        { [], "The deserialized dictionary is null." },
        { Encoding.UTF8.GetBytes("{}"), "The dictionary identifier is not valid. (Parameter 'id')" },
        {
            Encoding.UTF8.GetBytes("This isn't a dictionary."),
            "Unexpected character encountered while parsing value: T. Path '', line 0, position 0."
        },
    };

    private readonly TemporaryFolder _folder = new();
    private readonly string _path;

    public VpaxFileTests()
    {
        _path = Path.Combine(_folder.Path, "Sales.vpax");
    }

    public void Dispose()
    {
        _folder.Dispose();
    }

    [Fact]
    public void Read_ReturnsModelInFile()
    {
        using var stream = new MemoryStream(SampleVpaxFile.Create());

        var result = VpaxFile.Read(stream);

        Assert.True(result.IsSuccess);
        Assert.False(result.Value.IsObfuscated);
        var table = Assert.Single(result.Value.Tables);
        Assert.Equal("Sales", table.Name);
        Assert.Equal(1000, table.RowCount);
        Assert.Equal(["Amount", "Order Date"], table.Columns.Select(column => column.Name));
        Assert.Equal([DataType.Decimal, DataType.DateTime], table.Columns.Select(column => column.DataType));
        Assert.Equal([true, false], table.Columns.Select(column => column.IsReferenced));
    }

    [Fact]
    public void Read_ReturnsObfuscatedNamesWithoutDictionary()
    {
        using var stream = new MemoryStream(SampleVpaxFile.CreateObfuscated().File);

        var model = VpaxFile.Read(stream).Value;

        Assert.True(model.IsObfuscated);
        Assert.NotEqual("Sales", Assert.Single(model.Tables).Name);
    }

    [Fact]
    public void Read_ReturnsRealNamesWithDictionary()
    {
        var (file, dictionaryFile) = SampleVpaxFile.CreateObfuscated();
        using var stream = new MemoryStream(file);
        using var dictionary = new MemoryStream(dictionaryFile);

        var model = VpaxFile.Read(stream, dictionary).Value;

        Assert.False(model.IsObfuscated);
        var table = Assert.Single(model.Tables);
        Assert.Equal("Sales", table.Name);
        Assert.Equal(["Amount", "Order Date"], table.Columns.Select(column => column.Name));
    }

    [Fact]
    public void Read_AcceptsDictionaryOfAnyLibraryVersion()
    {
        var (file, dictionaryFile) = SampleVpaxFile.CreateObfuscated();
        var content = Encoding.UTF8.GetString(dictionaryFile);
        var otherVersion = content.Replace($"\"{VpaxObfuscator.Version}\"", "\"9.9.9\"");
        Assert.NotEqual(content, otherVersion);
        using var stream = new MemoryStream(file);
        using var dictionary = new MemoryStream(Encoding.UTF8.GetBytes(otherVersion));

        Assert.Equal("Sales", Assert.Single(VpaxFile.Read(stream, dictionary).Value.Tables).Name);
    }

    [Fact]
    public void Read_ReportsFileDeobfuscatedByOtherToolAsObfuscated()
    {
        var (file, dictionaryFile) = SampleVpaxFile.CreateObfuscated();
        using var stream = new MemoryStream();
        stream.Write(file);
        using var dictionary = new MemoryStream(dictionaryFile);
        new VpaxObfuscator().Deobfuscate(stream, ObfuscationDictionary.ReadFrom(dictionary));

        var model = VpaxFile.Read(stream).Value;

        // The library leaves the dictionary's ID in the file. Bravo 1.x shows the badge for such a file too.
        Assert.True(model.IsObfuscated);
        Assert.Equal("Sales", Assert.Single(model.Tables).Name);
    }

    [Theory]
    [MemberData(nameof(WrongDictionaries))]
    public void Read_ReturnsErrorForWrongDictionary(byte[] dictionaryFile, string detail)
    {
        using var stream = new MemoryStream(SampleVpaxFile.CreateObfuscated().File);
        using var dictionary = new MemoryStream(dictionaryFile);

        var result = VpaxFile.Read(stream, dictionary);

        Assert.Equal("analyze-model/deobfuscation-failed", result.Error?.Code);
        Assert.Equal(detail, result.Error?.Detail);
    }

    [Fact]
    public void Read_ReturnsErrorForDictionaryWithMissingNames()
    {
        var (file, dictionaryFile) = SampleVpaxFile.CreateObfuscated();
        var content = Encoding.UTF8.GetString(dictionaryFile).Replace("\"Obfuscated\":\"", "\"Obfuscated\":\"x");
        using var stream = new MemoryStream(file);
        using var dictionary = new MemoryStream(Encoding.UTF8.GetBytes(content));

        var result = VpaxFile.Read(stream, dictionary);

        Assert.Equal("analyze-model/deobfuscation-failed", result.Error?.Code);
        Assert.StartsWith("The obfuscated value was not found in the dictionary", result.Error?.Detail);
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

    [Fact]
    public void Save_WritesFileThatOtherToolsRead()
    {
        var result = VpaxFile.Save(_path, SampleVpaxFile.CreateContent(), TestContext.Current.CancellationToken);

        Assert.True(result.IsSuccess);
        // DAX Studio, Tabular Editor and Bravo 1.x look for these names. The library misspells the last one.
        string[] parts = ["DaxModel.json", "DaxVpaView.json", "Model.bim", "CompatabilityMode.txt"];
        using (var archive = ZipFile.OpenRead(_path))
        {
            Assert.Equal(parts, archive.Entries.Select(entry => entry.FullName).Intersect(parts));
        }

        using var file = File.OpenRead(_path);
        Assert.Equal("Sales", Assert.Single(VpaxFile.Read(file).Value.Tables).Name);
    }

    [Fact]
    public void Save_ObfuscatesOvpaxFile()
    {
        var path = Path.Combine(_folder.Path, "Sales.ovpax");

        VpaxFile.Save(path, SampleVpaxFile.CreateContent(), TestContext.Current.CancellationToken);

        using var file = File.OpenRead(path);
        Assert.NotEqual("Sales", Assert.Single(VpaxFile.Read(file).Value.Tables).Name);
    }

    [Fact]
    public void Save_KeepsTablesThatPageHides()
    {
        var content = SampleVpaxFile.CreateContent();
        content.DaxModel.Tables.Add(new Dax.Metadata.Table(content.DaxModel)
        {
            TableName = new Dax.Metadata.DaxName("LocalDateTable_1"),
            IsLocalDateTable = true,
        });

        VpaxFile.Save(_path, content, TestContext.Current.CancellationToken);

        var savedContent = VpaxTools.ImportVpax(_path, importDatabase: false);
        Assert.Equal(["Sales", "LocalDateTable_1"], savedContent.DaxModel.Tables.Select(table => table.TableName.Name));
        Assert.Single(new Model(savedContent.DaxModel).Tables);
    }

    [Fact]
    public void Save_ReplacesFile()
    {
        File.WriteAllBytes(_path, new byte[100_000]);

        var result = VpaxFile.Save(_path, SampleVpaxFile.CreateContent(), TestContext.Current.CancellationToken);

        Assert.True(result.IsSuccess);
        Assert.InRange(new FileInfo(_path).Length, 1, 50_000);
        using var file = File.OpenRead(_path);
        Assert.True(VpaxFile.Read(file).IsSuccess);
    }

    [Fact]
    public void Save_KeepsOldFileWhenCanceled()
    {
        File.WriteAllText(_path, "The old file");

        Assert.Throws<OperationCanceledException>(
            () => VpaxFile.Save(_path, SampleVpaxFile.CreateContent(), new CancellationToken(canceled: true)));

        Assert.Equal("The old file", File.ReadAllText(_path));
    }

    [Fact]
    public void Save_ReturnsErrorForLockedFile()
    {
        File.WriteAllText(_path, "The old file");
        using (File.Open(_path, FileMode.Open, FileAccess.Read, FileShare.None))
        {
            var result = VpaxFile.Save(_path, SampleVpaxFile.CreateContent(), TestContext.Current.CancellationToken);

            Assert.Equal("analyze-model/save-failed", result.Error?.Code);
            Assert.IsType<IOException>(result.Error?.Exception);
        }

        Assert.Equal("The old file", File.ReadAllText(_path));
    }

    [Fact]
    public void Save_ReturnsErrorForReadOnlyFile()
    {
        File.WriteAllText(_path, "The old file");
        File.SetAttributes(_path, FileAttributes.ReadOnly);

        var result = VpaxFile.Save(_path, SampleVpaxFile.CreateContent(), TestContext.Current.CancellationToken);

        // Otherwise the folder can't be deleted.
        File.SetAttributes(_path, FileAttributes.Normal);
        Assert.Equal("analyze-model/save-failed", result.Error?.Code);
        Assert.Equal("The old file", File.ReadAllText(_path));
    }

    [Fact]
    public void Save_ReturnsErrorForMissingFolder()
    {
        var path = Path.Combine(_folder.Path, "Missing", "Sales.vpax");

        var result = VpaxFile.Save(path, SampleVpaxFile.CreateContent(), TestContext.Current.CancellationToken);

        Assert.Equal("analyze-model/save-failed", result.Error?.Code);
    }

    [Fact]
    public void ValidatePath_RefusesOnlyObfuscatedFileWithDictionary()
    {
        File.WriteAllText(Path.Combine(_folder.Path, "Sales.ovpax.dict"), "");
        File.WriteAllText(Path.Combine(_folder.Path, "Sales.vpax.dict"), "");

        var result = VpaxFile.ValidatePath(Path.Combine(_folder.Path, "Sales.ovpax"));

        Assert.Equal("analyze-model/dictionary-exists", result.Error?.Code);
        Assert.True(VpaxFile.ValidatePath(Path.Combine(_folder.Path, "Sales 2.ovpax")).IsSuccess);
        // A plain file has no dictionary.
        Assert.True(VpaxFile.ValidatePath(_path).IsSuccess);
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
