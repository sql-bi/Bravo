using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Diagnostics.CodeAnalysis;
using System.IO;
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
    /// Gets the path of the template's file, or <see langword="null"/> if the address isn't a complete path.
    /// </summary>
    [JsonIgnore]
    public string? TemplatePath =>
        Uri.TryCreate(TemplateUri, UriKind.Absolute, out var address)
            && address.IsFile
            && Path.IsPathFullyQualified(address.LocalPath)
            ? address.LocalPath
            : null;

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
    [AllowNull]
    public DateDefaults Defaults { get; init => field = value ?? new DateDefaults(); } = new();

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
        // The template has its own range of years.
        AutoScanEnum.Disabled when IsCustom && !HasFixedYears => DateScanMode.Custom,
        AutoScanEnum.SelectedTablesColumns => DateScanMode.SelectedColumns,
        AutoScanEnum.ScanActiveRelationships => DateScanMode.ActiveRelationships,
        AutoScanEnum.ScanInactiveRelationships => DateScanMode.InactiveRelationships,
        AutoScanEnum.Full or AutoScanEnum.Disabled or null => DateScanMode.Full,
        _ => DateScanMode.Custom,
    };

    private bool HasFixedYears => FirstYear is not null && LastYear is not null;

    /// <summary>
    /// Returns a copy of the options with the ones that the page doesn't show.
    /// </summary>
    /// <param name="current">The options that the model stores, if any.</param>
    /// <param name="initial">The options that the chosen template starts from.</param>
    public DateConfiguration WithHiddenOptions(DateConfiguration? current, DateConfiguration initial)
    {
        // The author may have changed the template since the last update. As in Bravo 1.x, the stored options win.
        var template = current is not null && HasSameTemplate(current) ? current : initial;
        // If the scan is off, the years come from the template. Any other scan belongs to the model.
        var hasScan = current?.AutoScan is not (null or AutoScanEnum.Disabled);

        return this with
        {
            // These options change with the template.
            Name = template.Name,
            HolidaysAvailable = template.HolidaysAvailable,
            TimeIntelligenceAvailable = template.TimeIntelligenceAvailable,
            Defaults = Defaults.WithMissingOptions(template.Defaults),
            // These options stay in the model, whatever template the user chooses.
            AutoScan = AutoScan ?? (hasScan ? current!.AutoScan : template.AutoScan),
            AutoNaming = AutoNaming ?? current?.AutoNaming,
            ExceptTablesColumns = current?.ExceptTablesColumns,
            TableSingleInstanceMeasures = current?.TableSingleInstanceMeasures,
        };
    }

    /// <summary>
    /// Returns a copy of the options with another scan mode. A full scan drops the columns, because the library would
    /// scan only those.
    /// </summary>
    public DateConfiguration WithScan(DateScanMode mode, IReadOnlyList<string> columns)
    {
        var isFullScan = mode == DateScanMode.Full && !HasFixedYears;
        AutoScanEnum? autoScan = mode switch
        {
            DateScanMode.SelectedColumns => AutoScanEnum.SelectedTablesColumns,
            DateScanMode.ActiveRelationships => AutoScanEnum.ScanActiveRelationships,
            DateScanMode.InactiveRelationships => AutoScanEnum.ScanInactiveRelationships,
            DateScanMode.Full => AutoScanEnum.Full,
            // Only the model or the template knows what it is.
            DateScanMode.Custom => null,
            _ => throw new UnreachableException(),
        };

        return this with
        {
            AutoScan = HasFixedYears ? AutoScanEnum.Disabled : autoScan,
            OnlyTablesColumns = isFullScan ? [] : columns,
        };
    }

    /// <summary>
    /// Determines whether two sets of options belong to the same custom template. The ones that come with Bravo don't
    /// count, because nobody changes them.
    /// </summary>
    private bool HasSameTemplate(DateConfiguration other)
    {
        return IsCustom && other.IsCustom && string.Equals(
            TemplatePath ?? TemplateUri,
            other.TemplatePath ?? other.TemplateUri,
            StringComparison.OrdinalIgnoreCase);
    }
}
