using System;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text.Json.Nodes;
using Bravo.Core.Features.ManageDates;
using Bravo.Core.Policies;
using Bravo.Tests.Shared;
using Dax.Template.Enums;
using Microsoft.AnalysisServices.Tabular;
using Xunit;

namespace Bravo.Core.Tests.Features.ManageDates;

public sealed class DateTemplatesTests
{
    private static readonly string[] s_ids =
        ["Config-01", "Config-02", "Config-03", "Config-04", "Config-05", "Config-06", "Config-07"];

    private readonly DateTemplates _templates = new(ApplicationPolicies.None);

    public DateTemplatesTests()
    {
        Assert.SkipUnless(OperatingSystem.IsWindows(), "The library can only load templates from Windows paths.");
    }

    [Fact]
    public void GetConfigurations_ReturnsTemplatesWithTheirInitialOptions()
    {
        var configurations = _templates.GetConfigurations(CreateModel()).Value;

        Assert.Equal(s_ids, configurations.Select(configuration => configuration.Name));
        Assert.All(configurations, configuration =>
        {
            Assert.False(configuration.IsCurrent);
            Assert.False(configuration.IsCustom);
            Assert.Null(configuration.IsoFormat);
            Assert.Null(configuration.IsoTranslation);
            Assert.Equal(AutoScanEnum.Full, configuration.AutoScan);
            Assert.Equal([], configuration.OnlyTablesColumns);
            Assert.Null(configuration.FirstYear);
            Assert.Null(configuration.LastYear);
            Assert.Equal("US", configuration.IsoCountry);
            Assert.Equal([], configuration.TargetMeasures);
            Assert.Equal("Date", configuration.DateTableName);
            Assert.Equal("DateAutoTemplate", configuration.DateReferenceTableName);
            Assert.False(configuration.HolidaysEnabled);
            Assert.True(configuration.TimeIntelligenceAvailable);
            Assert.True(configuration.TimeIntelligenceEnabled);
        });
        Assert.All(configurations[..6], configuration => Assert.Equal(AutoNamingEnum.Prefix, configuration.AutoNaming));
        Assert.Null(configurations[6].AutoNaming);
    }

    [Fact]
    public void GetConfigurations_ReturnsHolidaysOnlyForTemplatesThatHaveThem()
    {
        var configurations = _templates.GetConfigurations(CreateModel()).Value;

        foreach (var configuration in configurations)
        {
            var isMonthly = configuration.Name is "Config-03" or "Config-04";
            Assert.Equal(!isMonthly, configuration.HolidaysAvailable);
            Assert.Equal(isMonthly ? null : "Holidays", configuration.HolidaysTableName);
            Assert.Equal(isMonthly ? null : "HolidaysDefinition", configuration.HolidaysDefinitionTableName);
        }
    }

    [Theory]
    [InlineData("en-US", DayOfWeek.Sunday)]
    [InlineData("it-IT", DayOfWeek.Monday)]
    public void GetConfigurations_StartsYearInJanuaryAndWeekAsInWindows(string culture, DayOfWeek firstDayOfWeek)
    {
        CultureInfo.CurrentCulture = CultureInfo.GetCultureInfo(culture);

        var configurations = _templates.GetConfigurations(CreateModel()).Value;

        var defaults = configurations.ToDictionary(
            configuration => configuration.Name!,
            configuration => configuration.Defaults);
        Assert.Equal(new DateDefaults { FirstDayOfWeek = firstDayOfWeek }, defaults["Config-01"]);
        // This template says July.
        var fiscalDefaults = new DateDefaults { FirstFiscalMonth = 1, FirstDayOfWeek = firstDayOfWeek };
        Assert.Equal(fiscalDefaults, defaults["Config-02"]);
        Assert.Equal(new DateDefaults(), defaults["Config-03"]);
        var weeklyDefaults = fiscalDefaults with
        {
            TypeStartFiscalYear = TypeStartFiscalYear.LastDayOfFiscalYear,
            QuarterWeekType = QuarterWeekType.Weekly445,
            WeeklyType = WeeklyType.Last,
        };
        Assert.Equal(weeklyDefaults, defaults["Config-07"]);
    }

    [Fact]
    public void GetConfigurations_ReturnsOptionsOfModelFirst()
    {
        // The address of the template is the one of another user.
        var configurations = _templates.GetConfigurations(SampleDateModel.Create()).Value;

        Assert.Equal(["Config-07", .. s_ids[..6]], configurations.Select(configuration => configuration.Name));
        Assert.Equal(
            [true, false, false, false, false, false, false],
            configurations.Select(configuration => configuration.IsCurrent));
    }

    [Fact]
    public void GetConfigurations_ReturnsEveryTemplateAfterCustomOne()
    {
        var model = SampleDateModel.Create();
        // The name of the file is the one of a template that comes with Bravo.
        SampleDateModel.SetOption(model, "isCustom", true);

        var configurations = _templates.GetConfigurations(model).Value;

        Assert.True(configurations[0].IsCustom);
        Assert.Equal(s_ids, configurations[1..].Select(configuration => configuration.Name));
    }

    /// <summary>
    /// Bravo 1.x needs an absolute address, but reads only the name of the file.
    /// </summary>
    [Fact]
    public void GetConfigurations_ReturnsAddressesWithoutFolder()
    {
        var configurations = _templates.GetConfigurations(CreateModel()).Value;

        Assert.Equal(
            s_ids.Select(id => $"file:///{id}.template.json"),
            configurations.Select(configuration => configuration.TemplateUri));
    }

    /// <summary>
    /// The templates of users have the same links, and Visual Studio Code reads the schemas from there.
    /// </summary>
    [Fact]
    public void Templates_LinkToSchemasOfRepository()
    {
        const string Address = "https://raw.githubusercontent.com/sql-bi/Bravo/main/src/Assets/ManageDates/Schemas/";
        var schemas = Directory.EnumerateFiles(Path.Combine(AppContext.BaseDirectory, "Schemas"));
        var files = Directory.EnumerateFiles(Path.Combine(AppContext.BaseDirectory, "DateTemplates"));

        var links = files.Select(file => (string?)JsonNode.Parse(File.ReadAllText(file))!["$schema"]).OfType<string>();

        Assert.Equal(
            schemas.Select(schema => Address + Path.GetFileName(schema)).Order(),
            links.Distinct().Order());
    }

    [Fact]
    public void GetConfigurations_ReturnsOnlyOptionsOfModelIfPolicyTurnsTemplatesOff()
    {
        var templates = new DateTemplates(new ApplicationPolicies { BuiltInTemplatesEnabled = false });

        Assert.Empty(templates.GetConfigurations(CreateModel()).Value);
        var current = Assert.Single(templates.GetConfigurations(SampleDateModel.Create()).Value);
        Assert.True(current.IsCurrent);
        Assert.Equal("Config-07", templates.Find(current)?.Id);
    }

    [Fact]
    public void GetConfigurations_ReturnsErrorForOptionsThatCannotBeRead()
    {
        var model = SampleDateModel.Create();
        SampleDateModel.SetOption(model, "firstYear", "last year");

        var error = _templates.GetConfigurations(model).Error;

        Assert.Equal("manage-dates/configuration-not-readable", error?.Code);
        Assert.Contains("$.firstYear", error?.Detail);
    }

    [Theory]
    [InlineData("file:///C:/Users/user/AppData/Local/Bravo/.temp/ManageDates/Templates/Config-02.template.json")]
    [InlineData(@"C:\Users\user\AppData\Local\Bravo\.temp\ManageDates\Templates\Config-02.template.json")]
    [InlineData("file:///Config-02.template.json")]
    [InlineData("tmdl:///Config-02.template.json")]
    [InlineData("Config-02.template.json")]
    [InlineData("config-02.TEMPLATE.json")]
    public void Find_UsesOnlyNameOfFile(string address)
    {
        var configuration = new DateConfiguration
        {
            TemplateUri = address,
        };

        Assert.Equal("Config-02", _templates.Find(configuration)?.Id);
        Assert.Null(_templates.Find(configuration with { IsCustom = true }));
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("file:///C:/Templates/Company.template.json")]
    public void Find_ReturnsNullForOtherTemplates(string? address)
    {
        Assert.Null(_templates.Find(new DateConfiguration { TemplateUri = address }));
    }

    private static Model CreateModel()
    {
        return SampleVpaxFile.CreateDatabase().Model;
    }
}
