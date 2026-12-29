using System.Collections.Generic;
using System.Diagnostics;
using System.Text.Json.Serialization;
using Dax.Template.Enums;

namespace Bravo.Core.Features.ManageDates;

/// <summary>
/// Represents the options of Manage Dates. Models store them as JSON, and Bravo 1.x reads and writes them too, so never
/// change the names of the properties.
/// </summary>
internal sealed record DateConfiguration
{
    /// <summary>
    /// Gets the address of the template's file. For a template that comes with Bravo, only the file name matters.
    /// </summary>
    public string? TemplateUri { get; init; }

    /// <summary>
    /// Gets a value indicating whether a user or an organization made the template.
    /// </summary>
    public bool IsCustom { get; init; }

    /// <summary>
    /// Gets a value indicating whether these are the options that were last applied to the model, rather than the
    /// initial ones of a template.
    /// </summary>
    [JsonIgnore]
    public bool IsCurrent { get; init; }

    public string? Name { get; init; }

    /// <summary>
    /// Gets the culture for the date formats, or <see langword="null"/> to use the model's culture.
    /// </summary>
    public string? IsoFormat { get; init; }

    /// <summary>
    /// Gets the culture for the names of the columns, or <see langword="null"/> to use English.
    /// </summary>
    public string? IsoTranslation { get; init; }

    /// <summary>
    /// Gets the kinds of columns to scan, or <see langword="null"/> to keep the ones that the model stores.
    /// </summary>
    public AutoScanEnum? AutoScan { get; init; }

    /// <summary>
    /// Gets the columns to scan, such as <c>'Sales'[Order Date]</c>. The name of a table, such as <c>Sales</c>, stands
    /// for all its date columns.
    /// </summary>
    public IReadOnlyList<string>? OnlyTablesColumns { get; init; }

    /// <summary>
    /// Gets the tables and columns that are never scanned. Only a custom template can set them.
    /// </summary>
    public IReadOnlyList<string>? ExceptTablesColumns { get; init; }

    /// <summary>
    /// Gets the two-letter code of the country whose holidays to add.
    /// </summary>
    public string? IsoCountry { get; init; }

    /// <summary>
    /// Gets the first year of the calendar, or <see langword="null"/> to take it from the scanned columns.
    /// </summary>
    public int? FirstYear { get; init; }

    /// <summary>
    /// Gets the last year of the calendar, or <see langword="null"/> to take it from the scanned columns.
    /// </summary>
    public int? LastYear { get; init; }

    /// <summary>
    /// Gets a value that specifies whether the names of the time intelligence measures start or end with the
    /// calculation, as in <c>YTD Total Amount</c> and <c>Total Amount YTD</c>.
    /// </summary>
    public AutoNamingEnum? AutoNaming { get; init; }

    /// <summary>
    /// Gets the names of the measures to create time intelligence for. An empty list stands for all the measures.
    /// </summary>
    public IReadOnlyList<string>? TargetMeasures { get; init; }

    /// <summary>
    /// Gets the name of the table for the measures that exist only once, such as <c>_ShowValueForDates</c>, or
    /// <see langword="null"/> to add them to the date table. Only a custom template can set it.
    /// </summary>
    public string? TableSingleInstanceMeasures { get; init; }

    /// <summary>
    /// Gets the options that only some templates have. The name comes from Bravo 1.x: these are the values in use, not
    /// only the initial ones.
    /// </summary>
    public DateDefaults? Defaults { get; init; }

    /// <summary>
    /// Gets a value indicating whether the template can create a date table. Every template of Bravo can, but Bravo 1.x
    /// ignores stored options that don't say so.
    /// </summary>
    public bool DateAvailable { get; } = true;

    /// <summary>
    /// Gets a value indicating whether the user wants a date table. It's always <see langword="true"/>, and Bravo 1.x
    /// needs it for the same reason as <see cref="DateAvailable"/>.
    /// </summary>
    public bool DateEnabled { get; } = true;

    /// <summary>
    /// Gets the name of the date table that report authors use. Its DAX expression is only a reference to the table
    /// named <see cref="DateReferenceTableName"/>.
    /// </summary>
    public string? DateTableName { get; init; }

    /// <summary>
    /// Gets the name of the hidden table that calculates the calendar.
    /// </summary>
    public string? DateReferenceTableName { get; init; }

    /// <summary>
    /// Gets a value indicating whether the template can add holidays.
    /// </summary>
    public bool HolidaysAvailable { get; init; }

    /// <summary>
    /// Gets a value indicating whether the user wants the holidays.
    /// </summary>
    public bool HolidaysEnabled { get; init; }

    [JsonIgnore]
    public bool HasHolidays => HolidaysAvailable && HolidaysEnabled;

    /// <summary>
    /// Gets the name of the hidden table that lists the dates of the holidays.
    /// </summary>
    public string? HolidaysTableName { get; init; }

    /// <summary>
    /// Gets the name of the hidden table with the rules that the dates of the holidays are calculated from.
    /// </summary>
    public string? HolidaysDefinitionTableName { get; init; }

    /// <summary>
    /// Gets a value indicating whether the template can add time intelligence measures.
    /// </summary>
    public bool TimeIntelligenceAvailable { get; init; }

    /// <summary>
    /// Gets a value indicating whether the user wants the time intelligence measures. As in Bravo 1.x, they're on if the
    /// model doesn't say so. Otherwise an update would delete them.
    /// </summary>
    public bool TimeIntelligenceEnabled { get; init; } = true;

    /// <summary>
    /// Gets a value that specifies which columns determine the years of the calendar. When both years are fixed, the
    /// scan is off, and this returns <see cref="DateScanMode.Full"/> so that it works again if the user clears one.
    /// </summary>
    [JsonIgnore]
    public DateScanMode ScanMode => AutoScan switch
    {
        AutoScanEnum.SelectedTablesColumns => DateScanMode.SelectedColumns,
        AutoScanEnum.ScanActiveRelationships => DateScanMode.ActiveRelationships,
        AutoScanEnum.ScanInactiveRelationships => DateScanMode.InactiveRelationships,
        AutoScanEnum.Full or AutoScanEnum.Disabled or null => DateScanMode.Full,
        _ => DateScanMode.Combined,
    };

    /// <summary>
    /// Returns a copy of the options that keeps what the model stores but the page doesn't show.
    /// </summary>
    public DateConfiguration WithHiddenOptions(DateConfiguration current)
    {
        return this with
        {
            AutoScan = AutoScan ?? current.AutoScan,
            ExceptTablesColumns = current.ExceptTablesColumns,
            TableSingleInstanceMeasures = current.TableSingleInstanceMeasures,
        };
    }

    /// <summary>
    /// Returns a copy of the options with another scan mode. A full scan drops the columns, because the library would
    /// scan only those.
    /// </summary>
    public DateConfiguration WithScan(DateScanMode mode, IReadOnlyList<string> columns)
    {
        var hasFixedYears = FirstYear is not null && LastYear is not null;
        var isFullScan = mode == DateScanMode.Full && !hasFixedYears;
        AutoScanEnum? autoScan = mode switch
        {
            DateScanMode.SelectedColumns => AutoScanEnum.SelectedTablesColumns,
            DateScanMode.ActiveRelationships => AutoScanEnum.ScanActiveRelationships,
            DateScanMode.InactiveRelationships => AutoScanEnum.ScanInactiveRelationships,
            DateScanMode.Full => AutoScanEnum.Full,
            // Only the model knows which modes are combined.
            DateScanMode.Combined => null,
            _ => throw new UnreachableException(),
        };

        return this with
        {
            AutoScan = hasFixedYears ? AutoScanEnum.Disabled : autoScan,
            OnlyTablesColumns = isFullScan ? [] : columns,
        };
    }
}
