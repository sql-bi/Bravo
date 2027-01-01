using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.Json.Nodes;
using System.Threading;
using Bravo.Core.Features.ManageDates;
using Bravo.Tests.Shared;
using Dax.Template.Enums;
using Dax.Template.Model;
using Microsoft.AnalysisServices.Tabular;
using Xunit;
using Model = Microsoft.AnalysisServices.Tabular.Model;

namespace Bravo.Core.Tests.Features.ManageDates;

public sealed class DateTablesUpdateTests : IDisposable
{
    private static readonly DateTemplateProvider s_templateProvider = SampleDateTemplate.CreateProvider();

    private readonly TemporaryFolder _folder = new();
    private readonly Model _model = SampleVpaxFile.CreateDatabase().CreateTrackedModel();

    public DateTablesUpdateTests()
    {
        Assert.SkipUnless(OperatingSystem.IsWindows(), "The library can only load templates from Windows paths.");
    }

    public void Dispose()
    {
        _folder.Dispose();
    }

    [Fact]
    public void Apply_ChangesModelAndStoresOptions()
    {
        var update = CreateUpdate("Config-07", configuration => configuration with
        {
            HolidaysEnabled = true,
            IsoCountry = "IT",
            DateTableName = "Calendar",
        });

        var stored = update.Apply(_model, CancellationToken.None).Value;

        Assert.Contains("DateAutoTemplate", GetExpression("Calendar"));
        Assert.Contains("VAR __IsoCountryHolidays = \"IT\"", GetExpression("Holidays"));
        Assert.True(_model.Tables["Sales"].Measures.Contains("Total Amount YTD"));
        Assert.False(_model.Tables["Sales"].Measures.Contains("YTD Amount"));
        var current = DateConfigurationProperty.Read(_model)!;
        Assert.Equal("Config-07", current.Name);
        Assert.Equal("Calendar", current.DateTableName);
        Assert.Equal(stored.Defaults, current.Defaults);
    }

    [Fact]
    public void Apply_CanBeRepeatedWithStoredOptions()
    {
        CreateUpdate("Config-01").Apply(_model, CancellationToken.None);
        var tables = _model.Tables.Select(table => table.Name).ToList();
        var measures = _model.Tables["Sales"].Measures.Select(measure => measure.Name).Order().ToList();

        var current = DateConfigurationProperty.Read(_model)!;
        var result = CreateUpdate("Config-01", _ => current).Apply(_model, CancellationToken.None);

        Assert.True(result.IsSuccess);
        Assert.Equal(tables, _model.Tables.Select(table => table.Name));
        Assert.Equal(measures, _model.Tables["Sales"].Measures.Select(measure => measure.Name).Order());
    }

    /// <summary>
    /// Bravo 1.x applies these options too, and stores them again.
    /// </summary>
    [Fact]
    public void Apply_KeepsOptionsThatPageDoesNotShow()
    {
        AddShipDate(_model);
        SampleDateModel.ApplyTo(_model);
        SampleDateModel.SetOption(_model, "exceptTablesColumns", new JsonArray("'Sales'[Order Date]"));
        SampleDateModel.SetOption(_model, "tableSingleInstanceMeasures", "Sales");
        var update = CreateUpdate("Config-01", configuration => configuration.WithScan(DateScanMode.Full, []));

        update.Apply(_model, CancellationToken.None);

        Assert.DoesNotContain("'Sales'[Order Date]", GetExpression("DateAutoTemplate"));
        Assert.Contains("'Sales'[Ship Date]", GetExpression("DateAutoTemplate"));
        Assert.True(_model.Tables["Sales"].Measures.Contains("_ShowValueForDates"));
        var current = DateConfigurationProperty.Read(_model)!;
        Assert.Equal(["'Sales'[Order Date]"], current.ExceptTablesColumns);
        Assert.Equal("Sales", current.TableSingleInstanceMeasures);
    }

    [Fact]
    public void Preview_UsesOptionsThatPageDoesNotShow()
    {
        AddShipDate(_model);
        SampleDateModel.ApplyTo(_model);
        SampleDateModel.SetOption(_model, "exceptTablesColumns", new JsonArray("'Sales'[Order Date]"));
        SampleDateModel.SetOption(_model, "tableSingleInstanceMeasures", "Sales");
        var otherModel = ((Database)_model.Database).CreateTrackedModel();
        var update = CreateUpdate("Config-01");

        var changes = update.Preview(_model, CancellationToken.None).Value;
        var tableChanges = update.PreviewTables(otherModel, CancellationToken.None).Value;

        Assert.DoesNotContain("'Sales'[Order Date]", GetTable(changes, "DateAutoTemplate").Expression);
        Assert.DoesNotContain("'Sales'[Order Date]", GetTable(tableChanges, "DateAutoTemplate").Expression);
        Assert.Contains(GetTable(changes, "Sales").Measures, measure => measure.Name == "_ShowValueForDates");
    }

    [Theory]
    [InlineData(nameof(DateScanMode.Custom), 3)]
    [InlineData(nameof(DateScanMode.Full), 127)]
    [InlineData(nameof(DateScanMode.ActiveRelationships), 2)]
    public void Apply_KeepsCombinedScanUntilUserChoosesAnother(string mode, int expectedScan)
    {
        AddShipDate(_model);
        SampleDateModel.ApplyTo(_model);
        SampleDateModel.SetOption(_model, "autoScan", 3);
        var scanMode = Enum.Parse<DateScanMode>(mode);
        var update = CreateUpdate(
            "Config-01",
            configuration => configuration.WithScan(scanMode, ["'Sales'[Ship Date]"]));

        update.Apply(_model, CancellationToken.None);

        Assert.Equal(expectedScan, (int)DateConfigurationProperty.Read(_model)!.AutoScan!);
        // The model has no relationships.
        Assert.Equal(
            scanMode != DateScanMode.ActiveRelationships,
            GetExpression("DateAutoTemplate").Contains("'Sales'[Ship Date]"));
    }

    /// <summary>
    /// The model has two measures of the user. Manage Dates created the third one, and now it removes it.
    /// </summary>
    [Theory]
    [InlineData("Config-01", 34 * 2, true)]
    [InlineData("Config-02", 34 * 2, true)]
    [InlineData("Config-03", 27 * 2, false)]
    [InlineData("Config-04", 27 * 2, false)]
    [InlineData("Config-05", 38 * 2, true)]
    [InlineData("Config-06", 38 * 2, true)]
    [InlineData("Config-07", 35 * 2, true)]
    public void Preview_ReturnsTablesAndMeasuresOfEveryTemplate(string id, int measureCount, bool hasHiddenMeasure)
    {
        var changes = Preview(id, configuration => configuration with
        {
            // The page keeps the naming of the first template, so this is also what Weekly gets.
            AutoNaming = AutoNamingEnum.Prefix,
        });

        Assert.Equal(["Date", "DateAutoTemplate", "Sales"], changes.ModifiedObjects.Select(table => table.Name));
        var sales = GetTable(changes, "Sales");
        Assert.Equal(measureCount, sales.Measures.Count);
        Assert.Contains(sales.Measures, measure => measure.Name == "YTD Total Amount");
        Assert.Empty(sales.Columns);
        var hiddenMeasures = GetTable(changes, "Date").Measures.Select(measure => measure.Name);
        Assert.Equal(hasHiddenMeasure ? ["_ShowValueForDates"] : [], hiddenMeasures);
        var removedTable = Assert.Single(changes.RemovedObjects);
        Assert.Equal("YTD Amount", Assert.Single(removedTable.Measures).Name);
    }

    [Theory]
    [InlineData("Config-01")]
    [InlineData("Config-07")]
    public void PreviewTables_ReturnsSameTablesAsPreview(string id)
    {
        var update = CreateUpdate(id, configuration => configuration with
        {
            HolidaysEnabled = true,
        });
        var otherModel = SampleVpaxFile.CreateDatabase().CreateTrackedModel();

        var tables = update.PreviewTables(_model, CancellationToken.None).Value.ModifiedObjects;
        var allTables = update.Preview(otherModel, CancellationToken.None).Value.ModifiedObjects;

        string[] names = ["Date", "DateAutoTemplate", "Holidays", "HolidaysDefinition"];
        Assert.Equal(names, tables.Select(table => table.Name));
        Assert.All(tables, table =>
        {
            var sameTable = allTables.Single(other => other.Name == table.Name);
            Assert.Equal(sameTable.Expression, table.Expression);
            Assert.Equal(sameTable.Columns.Select(column => column.Name), table.Columns.Select(column => column.Name));
            Assert.Empty(table.Measures);
        });
    }

    [Fact]
    public void PreviewTables_FailsIfMeasuresCannotBeCreated()
    {
        // The measures look for the date table among the visible ones.
        Preview("Config-01");
        _model.Tables["Date"].IsHidden = true;

        var error = CreateUpdate("Config-01").PreviewTables(_model, CancellationToken.None).Error;

        Assert.Equal("manage-dates/template-failed", error?.Code);
        Assert.Equal("No target tables found for attribute SQLBI_CalendarType=Calendar", error?.Detail);
    }

    [Fact]
    public void Preview_UsesChosenNames()
    {
        var changes = Preview("Config-01", configuration => configuration with
        {
            HolidaysEnabled = true,
            DateTableName = "Calendar",
            DateReferenceTableName = "Calendar Definition",
            HolidaysTableName = "Days Off",
            HolidaysDefinitionTableName = "DaysOffDefinition",
        });

        Assert.Equal(
            ["Calendar", "Calendar Definition", "Days Off", "DaysOffDefinition", "Sales"],
            changes.ModifiedObjects.Select(table => table.Name));
        Assert.Contains("'DaysOffDefinition'", GetTable(changes, "Days Off").Expression);
        Assert.Contains("'Days Off'", GetTable(changes, "Calendar Definition").Expression);
    }

    [Fact]
    public void Preview_UsesOptionsOfTemplate()
    {
        var changes = Preview("Config-07", configuration => configuration with
        {
            Defaults = new DateDefaults
            {
                FirstFiscalMonth = 4,
                FirstDayOfWeek = DayOfWeek.Saturday,
                TypeStartFiscalYear = TypeStartFiscalYear.FirstDayOfFiscalYear,
                QuarterWeekType = QuarterWeekType.Weekly544,
                WeeklyType = WeeklyType.Nearest,
            },
        });

        var expression = GetTable(changes, "DateAutoTemplate").Expression;
        Assert.Matches(@"VAR __FirstFiscalMonth = 4\s", expression);
        Assert.Matches(@"VAR __FirstDayOfWeek = 6\s", expression);
        Assert.Matches(@"VAR __TypeStartFiscalYear = 0\s", expression);
        Assert.Matches("""VAR __QuarterWeekType = "544"\s""", expression);
        Assert.Matches("""VAR __WeeklyType = "Nearest"\s""", expression);
    }

    [Fact]
    public void Preview_IgnoresOptionsThatTemplateDoesNotHave()
    {
        var changes = Preview("Config-01", configuration => configuration with
        {
            Defaults = FindTemplate("Config-07").Configuration.Defaults,
        });

        Assert.DoesNotContain("__WeeklyType", GetTable(changes, "DateAutoTemplate").Expression);
    }

    [Fact]
    public void Preview_ScansChosenColumnsOnly()
    {
        AddShipDate(_model);

        var fullScan = Preview("Config-01");
        var columnScan = Preview(
            "Config-01",
            configuration => configuration.WithScan(DateScanMode.SelectedColumns, ["'Sales'[Ship Date]"]));

        Assert.Contains("MIN ( 'Sales'[Order Date] )", GetTable(fullScan, "DateAutoTemplate").Expression);
        Assert.Contains("MIN ( 'Sales'[Ship Date] )", GetTable(fullScan, "DateAutoTemplate").Expression);
        Assert.DoesNotContain("'Sales'[Order Date]", GetTable(columnScan, "DateAutoTemplate").Expression);
        Assert.Contains("MIN ( 'Sales'[Ship Date] )", GetTable(columnScan, "DateAutoTemplate").Expression);
    }

    [Fact]
    public void Preview_UsesFixedYearsWithoutScan()
    {
        var changes = Preview("Config-01", configuration =>
        {
            var fixedYears = configuration with
            {
                FirstYear = 2020,
                LastYear = 2026,
            };

            return fixedYears.WithScan(DateScanMode.Full, []);
        });

        var expression = GetTable(changes, "DateAutoTemplate").Expression;
        Assert.Matches(@"VAR __FirstYear = 2020\s", expression);
        Assert.Matches(@"VAR __LastYear = 2026\s", expression);
        Assert.DoesNotContain("'Sales'[Order Date]", expression);
    }

    [Theory]
    [InlineData(null, "Month")]
    [InlineData("it-IT", "Mese")]
    [InlineData("it-CH", "Mese")]
    [InlineData("ja-JP", "Month")]
    public void Preview_TranslatesColumnsOfVisibleTable(string? culture, string columnName)
    {
        var changes = Preview("Config-01", configuration => configuration with
        {
            IsoFormat = culture,
            IsoTranslation = culture,
        });

        Assert.Contains(GetTable(changes, "Date").Columns, column => column.Name == columnName);
        Assert.Contains(GetTable(changes, "DateAutoTemplate").Columns, column => column.Name == "Month");
    }

    [Fact]
    public void Preview_FormatsDatesInChosenCulture()
    {
        var changes = Preview("Config-01", configuration => configuration with
        {
            IsoFormat = "it-IT",
        });

        Assert.Contains(", \"it-IT\" )", GetTable(changes, "DateAutoTemplate").Expression);
    }

    [Fact]
    public void Preview_AddsHolidaysOfChosenCountry()
    {
        var changes = Preview("Config-01", configuration => configuration with
        {
            HolidaysEnabled = true,
            IsoCountry = "IT",
        });

        Assert.Contains("VAR __IsoCountryHolidays = \"IT\"", GetTable(changes, "Holidays").Expression);
    }

    [Fact]
    public void Preview_CreatesMeasuresOnlyForChosenOnes()
    {
        var changes = Preview("Config-07", configuration => configuration with
        {
            AutoNaming = AutoNamingEnum.Prefix,
            TargetMeasures = ["Total Amount"],
        });

        var names = GetTable(changes, "Sales").Measures.Select(measure => measure.Name).ToList();
        Assert.Contains("YTD Total Amount", names);
        Assert.All(names, name => Assert.EndsWith(" Total Amount", name));
    }

    [Fact]
    public void Preview_RemovesMeasuresOfManageDatesWithoutTimeIntelligence()
    {
        var changes = Preview("Config-01", configuration => configuration with
        {
            TimeIntelligenceEnabled = false,
        });

        Assert.DoesNotContain(changes.ModifiedObjects, table => table.Measures.Count > 0);
        Assert.Equal("YTD Amount", Assert.Single(Assert.Single(changes.RemovedObjects).Measures).Name);
    }

    /// <summary>
    /// As in Bravo 1.x, the library goes by the names in the template, whoever created the tables.
    /// </summary>
    [Fact]
    public void Preview_WithoutHolidaysRemovesTablesByNamesOfTemplate()
    {
        foreach (var name in new[] { "Holidays", "HolidaysDefinition", "Days Off" })
        {
            _model.Tables.Add(new Table { Name = name });
        }

        Preview("Config-01", configuration => configuration with
        {
            HolidaysTableName = "Days Off",
        });

        Assert.False(_model.Tables.Contains("Holidays"));
        Assert.False(_model.Tables.Contains("HolidaysDefinition"));
        Assert.True(_model.Tables.Contains("Days Off"));
    }

    [Theory]
    [InlineData("sales", "DateAutoTemplate", "Holidays", false)]
    [InlineData("Date", " ", "Holidays", false)]
    [InlineData("Date", "DATE", "Holidays", false)]
    [InlineData("Holidays", "DateAutoTemplate", "Days Off", false)]
    [InlineData("Date", "DateAutoTemplate", "Sales", true)]
    public void Apply_RefusesTableNamesThatCannotBeUsed(
        string dateTableName,
        string dateReferenceTableName,
        string holidaysTableName,
        bool holidaysEnabled)
    {
        var update = CreateUpdate("Config-01", configuration => configuration with
        {
            DateTableName = dateTableName,
            DateReferenceTableName = dateReferenceTableName,
            HolidaysTableName = holidaysTableName,
            HolidaysEnabled = holidaysEnabled,
        });

        var error = update.Apply(_model, CancellationToken.None).Error;

        Assert.Equal("manage-dates/table-name-not-available", error?.Code);
        Assert.Equal(error, update.Preview(_model, CancellationToken.None).Error);
        Assert.False(_model.HasLocalChanges);
    }

    /// <summary>
    /// Bravo 1.x updates such a report too, although the library deletes a table called Holidays without holidays.
    /// </summary>
    [Fact]
    public void Apply_UpdatesDateTableThatUserCalledHolidays()
    {
        CreateUpdate("Config-01").Apply(_model, CancellationToken.None);
        _model.Tables["Date"].Name = "Holidays";
        var current = DateConfigurationProperty.Read(_model)!;

        var result = CreateUpdate("Config-01", _ => current).Apply(_model, CancellationToken.None);

        Assert.True(result.IsSuccess);
        Assert.Contains("DateAutoTemplate", GetExpression("Holidays"));
    }

    /// <summary>
    /// Bravo 1.x finds the template again through the address, and shows the name.
    /// </summary>
    [Fact]
    public void Apply_StoresAddressOfCustomTemplate()
    {
        var path = SampleDateTemplate.SavePackage(_folder.Path, "R&D dates", "Config-07");

        var result = CreateUpdate(LoadPackage(path)).Apply(_model, CancellationToken.None);

        Assert.True(result.IsSuccess);
        var current = DateConfigurationProperty.Read(_model)!;
        Assert.True(current.IsCustom);
        Assert.Equal("R&D dates", current.Name);
        Assert.Equal(new Uri(path).AbsoluteUri, current.TemplateUri);
        Assert.Equal(path, current.TemplatePath);
    }

    /// <summary>
    /// Bravo 1.x does the same. The author changes the package between the two updates.
    /// </summary>
    [Theory]
    [InlineData(true, "12", "Old")]
    [InlineData(false, "13", "New")]
    public void Apply_UsesStoredVariablesIfTemplateIsSame(
        bool isSameTemplate,
        string expectedMonths,
        string expectedName)
    {
        var path = SavePackage("Old", "12");
        CreateUpdate(LoadPackage(path)).Apply(_model, CancellationToken.None);
        var newPath = SavePackage("New", "13");
        if (isSameTemplate)
        {
            File.Move(newPath, path, overwrite: true);
            newPath = path;
        }

        // The page doesn't know this variable, so it doesn't send it.
        var update = CreateUpdate(LoadPackage(newPath), configuration => configuration with
        {
            Defaults = new DateDefaults(),
        });
        update.Apply(_model, CancellationToken.None);

        Assert.Contains($"VAR __MonthsInYear = {expectedMonths}", GetExpression("DateAutoTemplate"));
        Assert.Equal(expectedName, DateConfigurationProperty.Read(_model)!.Name);

        string SavePackage(string name, string months)
        {
            return SampleDateTemplate.SavePackage(
                _folder.Path,
                name,
                "Config-03",
                configuration => configuration["DefaultVariables"]!["__MonthsInYear"] = months);
        }
    }

    /// <summary>
    /// The calendar covers only the current year, and there are no measures to create time intelligence for.
    /// </summary>
    [Fact]
    public void Preview_WorksWithoutDateColumnsAndMeasures()
    {
        var sales = _model.Tables["Sales"];
        sales.Columns.Remove("Order Date");
        sales.Measures.Clear();

        var changes = Preview("Config-01");

        Assert.Contains("YEAR ( TODAY() )", GetTable(changes, "DateAutoTemplate").Expression);
        var measures = changes.ModifiedObjects.SelectMany(table => table.Measures);
        Assert.Equal("_ShowValueForDates", Assert.Single(measures).Name);
    }

    [Fact]
    public void Apply_ReturnsReasonForOptionsThatCannotBeRead()
    {
        SampleDateModel.ApplyTo(_model);
        SampleDateModel.SetOption(_model, "autoScan", "Full");
        var update = CreateUpdate("Config-01");

        var error = update.Apply(_model, CancellationToken.None).Error;

        Assert.Equal("manage-dates/configuration-not-readable", error?.Code);
        Assert.Contains("$.autoScan", error?.Detail);
        Assert.Equal(error?.Code, update.PreviewTables(_model, CancellationToken.None).Error?.Code);
    }

    [Fact]
    public void Apply_StopsWhenCanceled()
    {
        var update = CreateUpdate("Config-01");
        var canceledToken = new CancellationToken(canceled: true);

        Assert.ThrowsAny<OperationCanceledException>(() => update.Apply(_model, canceledToken));
        Assert.ThrowsAny<OperationCanceledException>(() => update.Preview(_model, canceledToken));
        Assert.ThrowsAny<OperationCanceledException>(() => update.PreviewTables(_model, canceledToken));
    }

    [Fact]
    public void GetDateTableRows_ReturnsRowsOfDateTable()
    {
        var update = CreateUpdate("Config-01", configuration => configuration with
        {
            DateTableName = "Calendar",
        });
        var changes = new ModelChanges();
        changes.AddTable(new Table { Name = "CALENDAR" }, isRemoved: false);

        Assert.Empty(update.GetDateTableRows(changes));

        var rows = new List<object> { new Dictionary<string, object>() };
        GetTable(changes, "CALENDAR").Preview = rows;

        Assert.Same(rows, update.GetDateTableRows(changes));
    }

    /// <summary>
    /// The range belongs to the template, so it stays only as long as the user keeps the template.
    /// </summary>
    [Fact]
    public void Apply_KeepsFixedRangeOfCustomTemplate()
    {
        var path = SampleDateTemplate.SavePackage(_folder.Path, "Fixed range", configure: configuration =>
        {
            configuration["AutoScan"] = "Disabled";
            configuration["FirstYearMin"] = 2015;
            configuration["LastYearMax"] = 2030;
        });
        var template = LoadPackage(path);

        // Once for a new report, and once for the same report.
        for (var i = 0; i < 2; i++)
        {
            var configuration = DateConfigurationProperty.Read(_model) ?? template.Configuration;
            CreateUpdate(template, _ => configuration.WithScan(configuration.ScanMode, []))
                .Apply(_model, CancellationToken.None);

            Assert.Contains("VAR __FirstYear = 2015", GetExpression("DateAutoTemplate"));
            Assert.Contains("VAR __LastYear = 2030", GetExpression("DateAutoTemplate"));
            Assert.Equal(AutoScanEnum.Disabled, DateConfigurationProperty.Read(_model)!.AutoScan);
        }

        var scanMode = DateConfigurationProperty.Read(_model)!.ScanMode;
        CreateUpdate("Config-01", configuration => configuration.WithScan(scanMode, []))
            .Apply(_model, CancellationToken.None);

        Assert.Contains("'Sales'[Order Date]", GetExpression("DateAutoTemplate"));
    }

    /// <summary>
    /// The page has no switch for the calendar, so it's always on. Bravo 1.x does the same.
    /// </summary>
    [Fact]
    public void Apply_CreatesCalendarEvenIfTemplateTurnsItOff()
    {
        var path = SampleDateTemplate.SavePackage(_folder.Path, "Off", configure: configuration =>
            FindEntry(configuration, "CustomDateTable")["IsEnabled"] = false);

        Assert.True(CreateUpdate(LoadPackage(path)).Apply(_model, CancellationToken.None).IsSuccess);

        Assert.True(_model.Tables.Contains("DateAutoTemplate"));
    }

    /// <summary>
    /// The page doesn't offer holidays for this template. Bravo 1.x refused it.
    /// </summary>
    [Fact]
    public void Apply_CreatesNoHolidaysTableIfTemplateLacksRules()
    {
        var path = SampleDateTemplate.SavePackage(_folder.Path, "Incomplete", configure: configuration =>
            configuration["Templates"]!.AsArray().Remove(FindEntry(configuration, "HolidaysDefinitionTable")));
        var template = LoadPackage(path);

        Assert.False(template.Configuration.HolidaysAvailable);
        Assert.True(CreateUpdate(template).Apply(_model, CancellationToken.None).IsSuccess);

        Assert.True(_model.Tables.Contains("DateAutoTemplate"));
        Assert.False(_model.Tables.Contains("Holidays"));
    }

    [Fact]
    public void Apply_CreatesOnlyMeasuresIfTemplateHasNoDates()
    {
        _model.Tables.Add(CreateCalculatedTable("Date"));
        var path = SampleDateTemplate.SavePackage(_folder.Path, "Measures", configure: configuration =>
        {
            var measures = configuration["Templates"]!.AsArray().Last()!.DeepClone();
            configuration["Templates"] = new JsonArray(measures);
        });
        var template = LoadPackage(path);

        Assert.Equal("Date", template.Configuration.DateTableName);
        Assert.Equal("DateAutoTemplate", template.Configuration.DateReferenceTableName);
        // The measures of this template look for a date table that Bravo has made.
        var error = CreateUpdate(template).Apply(_model, CancellationToken.None).Error;
        Assert.Equal("manage-dates/template-failed", error?.Code);
        Assert.Contains("No target tables found", error?.Detail);
        Assert.False(_model.Tables.Contains("DateAutoTemplate"));
    }

    private static void AddShipDate(Model model)
    {
        model.Tables["Sales"].Columns.Add(new DataColumn
        {
            Name = "Ship Date",
            DataType = DataType.DateTime,
            SourceColumn = "Ship Date",
        });
    }

    private static DateTablesUpdate CreateUpdate(
        string id,
        Func<DateConfiguration, DateConfiguration>? configure = null)
    {
        return CreateUpdate(FindTemplate(id), configure);
    }

    private static DateTablesUpdate CreateUpdate(
        DateTemplate template,
        Func<DateConfiguration, DateConfiguration>? configure = null)
    {
        var configuration = template.Configuration;

        return new DateTablesUpdate(template, configure is null ? configuration : configure(configuration));
    }

    private static Table CreateCalculatedTable(string name)
    {
        var table = new Table
        {
            Name = name,
        };
        table.Partitions.Add(new Partition
        {
            Name = name,
            Source = new CalculatedPartitionSource
            {
                Expression = "CALENDARAUTO()",
            },
        });

        return table;
    }

    private static JsonNode FindEntry(JsonObject configuration, string className)
    {
        return configuration["Templates"]!.AsArray().First(entry => (string?)entry!["Class"] == className)!;
    }

    private static DateTemplate FindTemplate(string id)
    {
        return s_templateProvider.FindAsync(id, CancellationToken.None).GetAwaiter().GetResult().Value;
    }

    private static DateTemplate LoadPackage(string path)
    {
        return DateTemplate.LoadPackage(path).Value;
    }

    private static ModelChanges.TableChanges GetTable(ModelChanges changes, string name)
    {
        return changes.ModifiedObjects.Single(table => table.Name == name);
    }

    private string GetExpression(string tableName)
    {
        return ((CalculatedPartitionSource)_model.Tables[tableName].Partitions[0].Source).Expression;
    }

    private ModelChanges Preview(string id, Func<DateConfiguration, DateConfiguration>? configure = null)
    {
        return CreateUpdate(id, configure).Preview(_model, CancellationToken.None).Value;
    }
}
