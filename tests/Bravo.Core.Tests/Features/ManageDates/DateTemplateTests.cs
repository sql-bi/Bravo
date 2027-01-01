using System;
using System.IO;
using System.Linq;
using System.Text.Json.Nodes;
using Bravo.Core.Features.ManageDates;
using Bravo.Tests.Shared;
using Xunit;

namespace Bravo.Core.Tests.Features.ManageDates;

public sealed class DateTemplateTests : IDisposable
{
    private readonly TemporaryFolder _folder = new();

    public DateTemplateTests()
    {
        Assert.SkipUnless(OperatingSystem.IsWindows(), "The library can only load templates from Windows paths.");
    }

    public void Dispose()
    {
        _folder.Dispose();
    }

    [Fact]
    public void LoadPackage_ReturnsOptionsOfTemplate()
    {
        var path = SampleDateTemplate.SavePackage(_folder.Path, "Contoso", "Config-07", configuration =>
        {
            configuration["IsoCountry"] = "IT";
            configuration["DefaultVariables"]!["__QuarterWeekType"] = "\"4-4-5\"";
        });

        var template = DateTemplate.LoadPackage(path).Value;

        Assert.Equal(DateTemplate.CreateId(path.ToUpperInvariant()), template.Id);
        var configuration = template.Configuration;
        Assert.True(configuration.IsCustom);
        Assert.False(configuration.IsCurrent);
        Assert.Equal("Contoso", configuration.Name);
        Assert.Equal("IT", configuration.IsoCountry);
        Assert.True(configuration.HolidaysAvailable);
        Assert.Equal("Date", configuration.DateTableName);
        Assert.Null(configuration.Defaults.QuarterWeekType);
        Assert.Equal(WeeklyType.Last, configuration.Defaults.WeeklyType);
    }

    [Fact]
    public void LoadPackage_UsesFileNameIfTemplateHasNoName()
    {
        var path = SampleDateTemplate.SavePackage(
            _folder.Path,
            "Sales.2026",
            configure: configuration => configuration.Remove("Name"));

        Assert.Equal("Sales.2026", DateTemplate.LoadPackage(path).Value.Configuration.Name);
    }

    [Theory]
    [InlineData("{")]
    [InlineData("")]
    [InlineData("[]")]
    [InlineData("""{ "name": "app", "version": "1.0" }""")]
    [InlineData("""{ "Config": "Standard" }""")]
    [InlineData("""{ "Config": { "Templates": [] } }""")]
    [InlineData("""{ "Config": { "Templates": "Standard" } }""")]
    public void LoadPackage_RefusesOtherFiles(string content)
    {
        var path = SampleDateTemplate.SaveFile(_folder.Path, "Other.package.json", content);

        var error = DateTemplate.LoadPackage(path).Error;

        Assert.Equal("manage-dates/template-not-readable", error?.Code);
        Assert.False(string.IsNullOrEmpty(error?.Detail));
    }

    [Fact]
    public void LoadPackage_RefusesTemplateWithSamePartTwice()
    {
        var path = SampleDateTemplate.SavePackage(_folder.Path, "Twice", configure: configuration =>
        {
            var entries = configuration["Templates"]!.AsArray();
            entries.Add(entries.Last()!.DeepClone());
        });

        var error = DateTemplate.LoadPackage(path).Error;

        Assert.Equal("manage-dates/template-not-readable", error?.Code);
        Assert.Contains("MeasuresTemplate", error?.Detail);
    }

    [Fact]
    public void LoadPackage_ReturnsReasonForFileThatCannotBeOpened()
    {
        var path = SampleDateTemplate.SavePackage(_folder.Path, "Locked");
        using var stream = File.Open(path, FileMode.Open, FileAccess.ReadWrite, FileShare.None);

        Assert.Equal("manage-dates/template-not-readable", DateTemplate.LoadPackage(path).Error?.Code);
    }

    [Theory]
    [InlineData("Missing.package.json")]
    [InlineData(@"Missing\Missing.package.json")]
    public void LoadPackage_ReturnsErrorIfFileIsGone(string name)
    {
        var result = DateTemplate.LoadPackage(Path.Combine(_folder.Path, name));

        Assert.Equal(ManageDatesErrors.TemplateFileNotFound, result.Error);
    }
}
