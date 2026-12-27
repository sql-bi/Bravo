using System;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Threading;
using Bravo.Core.Features.AnalyzeModel;
using Bravo.Tests.Shared;
using Dax.Vpax.Obfuscator;
using Dax.Vpax.Obfuscator.Common;
using Dax.Vpax.Tools;
using Xunit;

namespace Bravo.Core.Tests.Features.AnalyzeModel;

public sealed class ObfuscatedVpaxFileTests : IDisposable
{
    private const string OldFile = "The old file";

    private readonly string _dictionaryPath;
    private readonly TemporaryFolder _folder = new();
    private readonly string _path;

    public ObfuscatedVpaxFileTests()
    {
        _path = Path.Combine(_folder.Path, "Sales.ovpax");
        // This name must never change, or Bravo wouldn't recognize the dictionaries that it has already saved.
        _dictionaryPath = Path.Combine(_folder.Path, "Sales.ovpax.dict");
    }

    public void Dispose()
    {
        _folder.Dispose();
    }

    [Fact]
    public void HasDictionary_LooksForDictionaryNextToFile()
    {
        var file = new ObfuscatedVpaxFile(_path);
        File.WriteAllText(_path, OldFile);
        Assert.False(file.HasDictionary);

        File.WriteAllText(_dictionaryPath, "");

        Assert.True(file.HasDictionary);
    }

    [Fact]
    public void Save_HidesNames()
    {
        var model = SampleDaxModel.Create();
        model.ModelName = new Dax.Metadata.DaxName("Contoso");
        model.ServerName = new Dax.Metadata.DaxName("localhost:50000");
        var table = model.Tables[0];
        table.Description = new Dax.Metadata.DaxNote("What we sold");
        table.Measures.Add(new Dax.Metadata.Measure
        {
            Table = table,
            MeasureName = new Dax.Metadata.DaxName("Margin"),
            MeasureExpression = Dax.Metadata.DaxExpression.GetExpression("SUM ( Sales[Amount] ) * 0.42"),
            DisplayFolder = new Dax.Metadata.DaxNote("Secret folder"),
        });

        var result = Save(model);

        Assert.True(result.IsSuccess);
        using var archive = ZipFile.OpenRead(_path);
        // No DaxVpaView.json, Model.bim or CompatabilityMode.txt, which would show the real names.
        string[] parts = ["[Content_Types].xml", "DaxModel.json"];
        Assert.Equal(parts, archive.Entries.Select(entry => entry.FullName).Order());
        using var reader = new StreamReader(archive.GetEntry("DaxModel.json")!.Open());
        var content = reader.ReadToEnd();
        string[] realTexts = ["Sales", "Amount", "Order Date", "Contoso", "localhost", "sold", "Margin", "Secret"];
        Assert.DoesNotContain(realTexts, text => content.Contains(text, StringComparison.OrdinalIgnoreCase));
        Assert.Contains("\"RowsCount\":1000", content);
    }

    [Fact]
    public void Save_WritesDictionaryThatOtherToolsRead()
    {
        Save(SampleDaxModel.Create());

        var model = VpaxTools.ImportVpax(_path, importDatabase: false).DaxModel;
        Assert.NotEqual("Sales", model.Tables[0].TableName.Name);
        new VpaxObfuscator().Deobfuscate(model, ObfuscationDictionary.ReadFrom(_dictionaryPath));
        Assert.Equal("Sales", model.Tables[0].TableName.Name);
    }

    [Fact]
    public void Save_ReplacesFile()
    {
        File.WriteAllBytes(_path, new byte[100_000]);

        var result = Save(SampleDaxModel.Create());

        Assert.True(result.IsSuccess);
        Assert.InRange(new FileInfo(_path).Length, 1, 50_000);
        Assert.NotNull(VpaxTools.ImportVpax(_path, importDatabase: false).DaxModel);
    }

    [Fact]
    public void Save_ChangesNothingWhenCanceled()
    {
        File.WriteAllText(_path, OldFile);

        Assert.Throws<OperationCanceledException>(
            () => new ObfuscatedVpaxFile(_path).Save(SampleDaxModel.Create(), new CancellationToken(canceled: true)));

        AssertOnlyOldFile();
    }

    [Fact]
    public void Save_ReturnsErrorWhenObfuscationFails()
    {
        File.WriteAllText(_path, OldFile);
        var model = SampleDaxModel.Create();
        // The library refuses a model that is already obfuscated.
        new VpaxObfuscator().Obfuscate(model);

        var result = Save(model);

        Assert.Equal("analyze-model/obfuscation-failed", result.Error?.Code);
        Assert.Equal("The model has already been obfuscated.", result.Error?.Detail);
        AssertOnlyOldFile();
    }

    [Fact]
    public void Save_NeverReplacesDictionary()
    {
        File.WriteAllText(_path, OldFile);
        File.WriteAllText(_dictionaryPath, "The old dictionary");

        var result = Save(SampleDaxModel.Create());

        Assert.Equal("analyze-model/save-failed", result.Error?.Code);
        Assert.Equal(OldFile, File.ReadAllText(_path));
        Assert.Equal("The old dictionary", File.ReadAllText(_dictionaryPath));
    }

    [Fact]
    public void Save_LeavesNoDictionaryForLockedFile()
    {
        File.WriteAllText(_path, OldFile);
        using (File.Open(_path, FileMode.Open, FileAccess.Read, FileShare.None))
        {
            var result = Save(SampleDaxModel.Create());

            Assert.Equal("analyze-model/save-failed", result.Error?.Code);
        }

        AssertOnlyOldFile();
    }

    [Fact]
    public void Save_LeavesNoDictionaryForReadOnlyFile()
    {
        File.WriteAllText(_path, OldFile);
        File.SetAttributes(_path, FileAttributes.ReadOnly);

        var result = Save(SampleDaxModel.Create());

        // Otherwise the folder can't be deleted.
        File.SetAttributes(_path, FileAttributes.Normal);
        Assert.Equal("analyze-model/save-failed", result.Error?.Code);
        AssertOnlyOldFile();
    }

    private void AssertOnlyOldFile()
    {
        Assert.Equal([_path], Directory.GetFileSystemEntries(_folder.Path));
        Assert.Equal(OldFile, File.ReadAllText(_path));
    }

    private Result Save(Dax.Metadata.Model daxModel)
    {
        return new ObfuscatedVpaxFile(_path).Save(daxModel, TestContext.Current.CancellationToken);
    }
}
