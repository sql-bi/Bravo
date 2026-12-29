using System;
using System.Text.Json;
using System.Text.Json.Nodes;
using Bravo.Core.Features.ManageDates;
using Bravo.Tests.Shared;
using Dax.Template.Enums;
using Microsoft.AnalysisServices.Tabular;
using Xunit;

namespace Bravo.Core.Tests.Features.ManageDates;

public sealed class DateConfigurationPropertyTests
{
    private readonly Model _model = SampleDateModel.Create();

    [Fact]
    public void Read_ReturnsOptionsThatBravo1Stored()
    {
        var configuration = DateConfigurationProperty.Read(_model);

        Assert.NotNull(configuration);
        Assert.True(configuration.IsCurrent);
        Assert.False(configuration.IsCustom);
        Assert.Equal(SampleDateModel.TemplateUri, configuration.TemplateUri);
        Assert.Equal("Config-07", configuration.Name);
        Assert.Equal("it-IT", configuration.IsoFormat);
        Assert.Equal("it-IT", configuration.IsoTranslation);
        Assert.Equal(AutoScanEnum.SelectedTablesColumns, configuration.AutoScan);
        Assert.Equal(["Sales", "'Sales'[Order Date]"], configuration.OnlyTablesColumns);
        Assert.Equal("IT", configuration.IsoCountry);
        Assert.Equal(2020, configuration.FirstYear);
        Assert.Null(configuration.LastYear);
        Assert.Equal(AutoNamingEnum.Prefix, configuration.AutoNaming);
        Assert.Equal(["Total Amount"], configuration.TargetMeasures);
        var defaults = new DateDefaults
        {
            FirstFiscalMonth = 7,
            FirstDayOfWeek = DayOfWeek.Monday,
            TypeStartFiscalYear = TypeStartFiscalYear.LastDayOfFiscalYear,
            QuarterWeekType = QuarterWeekType.Weekly454,
            WeeklyType = WeeklyType.Nearest,
        };
        Assert.Equal(defaults, configuration.Defaults);
        Assert.Equal("Date", configuration.DateTableName);
        Assert.Equal("DateAutoTemplate", configuration.DateReferenceTableName);
        Assert.True(configuration.HolidaysAvailable);
        Assert.True(configuration.HolidaysEnabled);
        Assert.Equal("Holidays", configuration.HolidaysTableName);
        Assert.Equal("HolidaysDefinition", configuration.HolidaysDefinitionTableName);
        Assert.True(configuration.TimeIntelligenceAvailable);
        Assert.True(configuration.TimeIntelligenceEnabled);
    }

    [Fact]
    public void Read_LeavesOutValuesThatBravoDoesNotKnow()
    {
        SampleDateModel.SetOption(_model, "defaults", new JsonObject
        {
            ["firstFiscalMonth"] = 7,
            ["firstDayOfWeek"] = 9,
            ["typeStartFiscalYear"] = 2,
            ["quarterWeekType"] = 455,
            ["weeklyType"] = 2,
        });

        var configuration = DateConfigurationProperty.Read(_model)!;

        Assert.Equal(new DateDefaults { FirstFiscalMonth = 7 }, configuration.Defaults);

        SampleDateModel.SetOption(_model, "autoNaming", 5);

        Assert.Null(DateConfigurationProperty.Read(_model)!.AutoNaming);
    }

    [Fact]
    public void Read_FollowsRenamedTables()
    {
        _model.Tables["Date"].Name = "Calendar";
        _model.Tables["DateAutoTemplate"].Name = "Calendar Definition";
        _model.Tables["Holidays"].Name = "Days Off";
        _model.Tables["HolidaysDefinition"].Name = "Days Off Definition";

        var configuration = DateConfigurationProperty.Read(_model)!;

        Assert.Equal("Calendar", configuration.DateTableName);
        Assert.Equal("Calendar Definition", configuration.DateReferenceTableName);
        Assert.Equal("Days Off", configuration.HolidaysTableName);
        Assert.Equal("Days Off Definition", configuration.HolidaysDefinitionTableName);
    }

    [Fact]
    public void Read_KeepsStoredNameIfSeveralTablesMatch()
    {
        _model.Tables["Date"].Name = "Calendar";
        var copy = _model.Tables["Calendar"].Clone();
        copy.Name = "Calendar Copy";
        _model.Tables.Add(copy);

        Assert.Equal("Date", DateConfigurationProperty.Read(_model)!.DateTableName);
    }

    [Fact]
    public void Read_IgnoresHolidaysTablesIfHolidaysAreOff()
    {
        SampleDateModel.SetOption(_model, "holidaysEnabled", false);
        _model.Tables["Holidays"].Name = "Days Off";

        Assert.Equal("Holidays", DateConfigurationProperty.Read(_model)!.HolidaysTableName);

        _model.Tables.Remove("Date");
        _model.Tables.Remove("DateAutoTemplate");

        Assert.Null(DateConfigurationProperty.Read(_model));
    }

    [Fact]
    public void Read_ReturnsNullIfUserDeletedTables()
    {
        foreach (var name in new[] { "Date", "DateAutoTemplate", "Holidays", "HolidaysDefinition" })
        {
            Assert.NotNull(DateConfigurationProperty.Read(_model));
            _model.Tables.Remove(name);
        }

        Assert.Null(DateConfigurationProperty.Read(_model));
    }

    [Fact]
    public void Read_ReturnsNullWithoutStoredOptions()
    {
        _model.ExtendedProperties.Clear();

        Assert.Null(DateConfigurationProperty.Read(_model));
    }

    [Theory]
    [InlineData("")]
    [InlineData("{")]
    [InlineData("""{"autoScan":"Full"}""")]
    public void Read_ThrowsForInvalidOptions(string json)
    {
        SampleDateModel.SetConfiguration(_model, json);

        Assert.Throws<JsonException>(() => DateConfigurationProperty.Read(_model));
    }
}
