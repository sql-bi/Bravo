using System.IO;
using System.Linq;
using Dax.Template;
using Dax.Template.Interfaces;
using Dax.Template.Tables;

namespace Bravo.Core.Features.ManageDates;

/// <summary>
/// Represents one of the templates that come with Bravo.
/// </summary>
internal sealed class DateTemplate
{
    private readonly string _path;

    private DateTemplate(string path, DateConfiguration configuration)
    {
        _path = path;
        Configuration = configuration;
    }

    /// <summary>
    /// Gets the name of the template's file without its extension, such as <c>Config-01</c>.
    /// </summary>
    public string Id => Configuration.Name!;

    /// <summary>
    /// Gets the options that a new calendar starts from.
    /// </summary>
    public DateConfiguration Configuration { get; }

    public static DateTemplate LoadFromFile(string path)
    {
        var template = Package.LoadFromFile(path).Configuration;

        return new DateTemplate(path, CreateConfiguration(template, Path.GetFileName(path)));
    }

    /// <summary>
    /// Creates the library's engine, which applies the template with the given options. If an option has no value, the
    /// template's own value applies.
    /// </summary>
    public Engine CreateEngine(DateConfiguration configuration)
    {
        // The library changes a package while it applies it, so load a new one every time.
        var package = Package.LoadFromFile(_path);
        SetOptions(package.Configuration, configuration);
        SetTables(package.Configuration, configuration);
        SetHolidays(package.Configuration, configuration);

        // The constructor excludes the template's tables from the scan by name, so set the names first.
        return new Engine(package);
    }

    private static DateConfiguration CreateConfiguration(TemplateConfiguration template, string fileName)
    {
        return new DateConfiguration
        {
            // Bravo 1.x stores the path on the user's computer, but reads only the file name.
            TemplateUri = $"file:///{fileName}",
            Name = template.Name,
            IsoFormat = template.IsoFormat,
            IsoTranslation = template.IsoTranslation,
            AutoScan = template.AutoScan,
            OnlyTablesColumns = template.OnlyTablesColumns,
            IsoCountry = template.IsoCountry,
            FirstYear = template.FirstYear,
            LastYear = template.LastYear,
            AutoNaming = template.AutoNaming,
            TargetMeasures = template.TargetMeasures?.Select(measure => measure.Name!).ToArray(),
            Defaults = DateDefaults.FromVariables(template.DefaultVariables),
            DateTableName = template.DatesEntry.Table,
            DateReferenceTableName = template.DatesEntry.ReferenceTable,
            HolidaysAvailable = template.HolidaysEntry is not null && template.HolidaysDefinitionEntry is not null,
            HolidaysTableName = template.HolidaysEntry?.Table,
            HolidaysDefinitionTableName = template.HolidaysDefinitionEntry?.Table,
            TimeIntelligenceAvailable = template.MeasuresEntry is not null,
        };
    }

    private static void SetOptions(TemplateConfiguration template, DateConfiguration configuration)
    {
        template.IsoFormat = configuration.IsoFormat ?? template.IsoFormat;
        template.IsoTranslation = configuration.IsoTranslation ?? template.IsoTranslation;
        template.AutoScan = configuration.AutoScan ?? template.AutoScan;
        template.IsoCountry = configuration.IsoCountry ?? template.IsoCountry;
        template.AutoNaming = configuration.AutoNaming ?? template.AutoNaming;
        template.TableSingleInstanceMeasures =
            configuration.TableSingleInstanceMeasures ?? template.TableSingleInstanceMeasures;
        configuration.Defaults?.CopyTo(template.DefaultVariables);

        if (configuration.OnlyTablesColumns is { Count: > 0 } columns)
        {
            template.OnlyTablesColumns = [.. columns];
        }

        if (configuration.ExceptTablesColumns is { Count: > 0 } excludedColumns)
        {
            template.ExceptTablesColumns = [.. excludedColumns];
        }

        if (configuration.TargetMeasures is { Count: > 0 } measures)
        {
            template.TargetMeasures = [.. measures.Select(CreateTargetMeasure)];
        }

        if (configuration.FirstYear is { } firstYear)
        {
            template.FirstYear = firstYear;
            template.FirstYearMin = firstYear;
            template.FirstYearMax = firstYear;
        }

        if (configuration.LastYear is { } lastYear)
        {
            template.LastYear = lastYear;
            template.LastYearMin = lastYear;
            template.LastYearMax = lastYear;
        }
    }

    private static void SetTables(TemplateConfiguration template, DateConfiguration configuration)
    {
        template.DatesEntry.Table = configuration.DateTableName ?? template.DatesEntry.Table;
        template.DatesEntry.ReferenceTable = configuration.DateReferenceTableName ?? template.DatesEntry.ReferenceTable;

        if (template.MeasuresEntry is { } measures)
        {
            measures.IsEnabled = configuration.TimeIntelligenceEnabled;
        }
    }

    private static void SetHolidays(TemplateConfiguration template, DateConfiguration configuration)
    {
        if (template.HolidaysEntry is not { } holidays || template.HolidaysDefinitionEntry is not { } definition)
        {
            return;
        }

        holidays.IsEnabled = configuration.HolidaysEnabled;
        definition.IsEnabled = configuration.HolidaysEnabled;
        // With holidays off, the library deletes the tables that have the names in the template. As in Bravo 1.x, it
        // leaves a table that the user has renamed.
        if (configuration.HolidaysEnabled)
        {
            holidays.Table = configuration.HolidaysTableName ?? holidays.Table;
            definition.Table = configuration.HolidaysDefinitionTableName ?? definition.Table;
            template.HolidaysReference!.TableName = holidays.Table;
            template.HolidaysDefinitionTable = definition.Table;
        }
    }

    private static IMeasureTemplateConfig.TargetMeasure CreateTargetMeasure(string name)
    {
        return new IMeasureTemplateConfig.TargetMeasure
        {
            Name = name,
        };
    }
}
