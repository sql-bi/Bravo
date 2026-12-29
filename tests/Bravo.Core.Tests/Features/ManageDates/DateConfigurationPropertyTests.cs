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
    public void Read_TurnsTimeIntelligenceOnIfModelDoesNotSay()
    {
        SampleDateModel.SetConfiguration(_model, """{"name":"Config-01"}""");

        Assert.True(DateConfigurationProperty.Read(_model)!.TimeIntelligenceEnabled);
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

    /// <summary>
    /// Bravo 1.0.14 reads this text, so don't change it. Without <c>dateAvailable</c> and <c>dateEnabled</c>, it ignores
    /// all the options.
    /// </summary>
    [Fact]
    public void Write_StoresOptionsAsBravo1ReadsThem()
    {
        var configuration = DateConfigurationProperty.Read(_model)! with
        {
            TemplateUri = "file:///Config-07.template.json",
            ExceptTablesColumns = ["Customers"],
            TableSingleInstanceMeasures = "Sales",
        };

        DateConfigurationProperty.Write(_model, configuration);

        var property = Assert.IsType<JsonExtendedProperty>(Assert.Single(_model.ExtendedProperties));
        Assert.Equal("SQLBI_BRAVO_ManageDatesConfiguration", property.Name);
        var expected = JsonNode.Parse("""
            {
              "templateUri": "file:///Config-07.template.json",
              "isCustom": false,
              "name": "Config-07",
              "isoFormat": "it-IT",
              "isoTranslation": "it-IT",
              "autoScan": 1,
              "onlyTablesColumns": ["Sales", "'Sales'[Order Date]"],
              "exceptTablesColumns": ["Customers"],
              "isoCountry": "IT",
              "firstYear": 2020,
              "autoNaming": 1,
              "targetMeasures": ["Total Amount"],
              "tableSingleInstanceMeasures": "Sales",
              "defaults": {
                "firstFiscalMonth": 7,
                "firstDayOfWeek": 1,
                "typeStartFiscalYear": 1,
                "quarterWeekType": 454,
                "weeklyType": 1
              },
              "dateAvailable": true,
              "dateEnabled": true,
              "dateTableName": "Date",
              "dateReferenceTableName": "DateAutoTemplate",
              "holidaysAvailable": true,
              "holidaysEnabled": true,
              "holidaysTableName": "Holidays",
              "holidaysDefinitionTableName": "HolidaysDefinition",
              "timeIntelligenceAvailable": true,
              "timeIntelligenceEnabled": true
            }
            """);
        Assert.True(JsonNode.DeepEquals(expected, JsonNode.Parse(property.Value)), property.Value);
    }

    [Fact]
    public void Write_AddsPropertyToNewModel()
    {
        _model.ExtendedProperties.Clear();

        DateConfigurationProperty.Write(_model, new DateConfiguration { Name = "Config-01" });

        Assert.Equal("Config-01", DateConfigurationProperty.Read(_model)?.Name);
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
