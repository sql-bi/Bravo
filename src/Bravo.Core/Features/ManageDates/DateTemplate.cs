using System;
using System.IO;
using System.Linq;
using System.Security.Cryptography;
using System.Text;
using Dax.Template;
using Dax.Template.Interfaces;
using Dax.Template.Tables;

namespace Bravo.Core.Features.ManageDates;

/// <summary>
/// Represents a template that Manage Dates can apply: one that comes with Bravo, or the package of a custom one.
/// </summary>
internal sealed class DateTemplate
{
    private const string DefaultDateReferenceTableName = "DateAutoTemplate";
    private const string DefaultDateTableName = "Date";

    private readonly string _path;

    private DateTemplate(string id, string path, DateConfiguration configuration)
    {
        Id = id;
        _path = path;
        Configuration = configuration;
    }

    /// <summary>
    /// Gets the ID of the template. For one that comes with Bravo, it's the name of the file without its extension,
    /// such as <c>Config-01</c>.
    /// </summary>
    public string Id { get; }

    /// <summary>
    /// Gets the options that a new calendar starts from.
    /// </summary>
    public DateConfiguration Configuration { get; }

    /// <summary>
    /// Creates the ID of a custom template. A file always gets the same ID.
    /// </summary>
    public static string CreateId(string path)
    {
        // Hash the path, because it can contain the name of a Windows user and the Manage Dates page doesn't need it.
        // Windows ignores the case of paths.
        return Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(path.ToUpperInvariant())));
    }

    /// <summary>
    /// Loads a template that comes with Bravo.
    /// </summary>
    public static DateTemplate LoadBuiltIn(string path)
    {
        var template = Package.LoadFromFile(path).Configuration;
        var configuration = CreateConfiguration(template) with
        {
            // Bravo 1.x stores the path on the user's computer, but reads only the file name.
            TemplateUri = $"file:///{Path.GetFileName(path)}",
        };

        return new DateTemplate(template.Name!, path, configuration);
    }

    /// <summary>
    /// Loads a custom template. Returns an error if the file is gone, can't be opened or isn't a template. Errors
    /// inside a template, such as a missing part or wrong DAX, appear only when it's applied.
    /// </summary>
    public static Result<DateTemplate> LoadPackage(string path)
    {
        try
        {
            var template = Package.LoadFromFile(path).Configuration;
            if (template.Templates is not { Length: > 0 })
            {
                // The library accepts any JSON object.
                throw new InvalidDataException("The file doesn't contain a date template.");
            }

            var configuration = CreateConfiguration(template) with
            {
                TemplateUri = template.TemplateUri,
                IsCustom = true,
            };

            return new DateTemplate(CreateId(path), path, configuration);
        }
        catch (Exception exception) when (exception is FileNotFoundException or DirectoryNotFoundException)
        {
            return ManageDatesErrors.TemplateFileNotFound;
        }
        // The library doesn't document the exceptions that it throws.
        catch (Exception exception)
        {
            return ManageDatesErrors.TemplateNotReadable(exception);
        }
    }

    /// <summary>
    /// Returns a copy of the template with the address that a report stores.
    /// </summary>
    public DateTemplate WithAddress(string? templateUri)
    {
        var configuration = Configuration with
        {
            TemplateUri = templateUri,
        };

        return new DateTemplate(Id, _path, configuration);
    }

    /// <summary>
    /// Creates the source of a new template, which starts as a copy of this one. Call this only on a template that
    /// comes with Bravo.
    /// </summary>
    public DateTemplateSource CreateSource(string name)
    {
        return DateTemplateSource.Create(_path, name);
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

    private static DateConfiguration CreateConfiguration(TemplateConfiguration template)
    {
        return new DateConfiguration
        {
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
            // A custom template can leave out the names, or the whole date table, but the page always asks for them.
            DateTableName = template.DatesEntry?.Table ?? DefaultDateTableName,
            DateReferenceTableName = template.DatesEntry?.ReferenceTable ?? DefaultDateReferenceTableName,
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
        configuration.Defaults.CopyTo(template.DefaultVariables);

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
        if (template.DatesEntry is { } dates)
        {
            dates.IsEnabled = configuration.DateEnabled;
            dates.Table = configuration.DateTableName ?? dates.Table;
            dates.ReferenceTable = configuration.DateReferenceTableName ?? dates.ReferenceTable;
        }

        if (template.MeasuresEntry is { } measures)
        {
            measures.IsEnabled = configuration.TimeIntelligenceEnabled;
        }
    }

    private static void SetHolidays(TemplateConfiguration template, DateConfiguration configuration)
    {
        if (template.HolidaysEntry is not { } holidays || template.HolidaysDefinitionEntry is not { } definition)
        {
            // The page doesn't offer holidays for this template. Without the rules, their table would be of no use.
            if (template.HolidaysDefinitionEntry is null)
            {
                template.HolidaysEntry?.IsEnabled = false;
            }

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
