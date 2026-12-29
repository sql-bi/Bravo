using System.Collections.Generic;
using System.Text.Json.Serialization;
using Bravo.Core.Features.ManageDates;
using Dax.Template.Enums;

namespace Bravo.Host.Features.ManageDates;

/// <summary>
/// Represents the options that the user can choose. The address of the template isn't one of them, so the page can't
/// make Bravo read another file.
/// </summary>
[method: JsonConstructor]
internal sealed record DateOptionsInfo(
    DateDefaultsInfo Defaults,
    DateScanMode ScanMode,
    IReadOnlyList<string> ScanColumns,
    IReadOnlyList<string> TargetMeasures,
    bool HolidaysEnabled,
    bool TimeIntelligenceEnabled,
    string? IsoFormat = null,
    string? IsoTranslation = null,
    string? IsoCountry = null,
    int? FirstYear = null,
    int? LastYear = null,
    AutoNamingEnum? AutoNaming = null,
    string? DateTableName = null,
    string? DateReferenceTableName = null,
    string? HolidaysTableName = null,
    string? HolidaysDefinitionTableName = null)
{
    public DateOptionsInfo(DateConfiguration configuration)
        : this(
            new DateDefaultsInfo(configuration.Defaults ?? new DateDefaults()),
            configuration.ScanMode,
            configuration.OnlyTablesColumns ?? [],
            configuration.TargetMeasures ?? [],
            configuration.HolidaysEnabled,
            configuration.TimeIntelligenceEnabled,
            configuration.IsoFormat,
            configuration.IsoTranslation,
            configuration.IsoCountry,
            configuration.FirstYear,
            configuration.LastYear,
            configuration.AutoNaming,
            configuration.DateTableName,
            configuration.DateReferenceTableName,
            configuration.HolidaysTableName,
            configuration.HolidaysDefinitionTableName)
    {
    }

    public DateConfiguration ToDateConfiguration(DateTemplate template)
    {
        var configuration = template.Configuration with
        {
            IsoFormat = IsoFormat,
            IsoTranslation = IsoTranslation,
            IsoCountry = IsoCountry,
            FirstYear = FirstYear,
            LastYear = LastYear,
            AutoNaming = AutoNaming,
            TargetMeasures = TargetMeasures,
            Defaults = Defaults.ToDateDefaults(),
            DateTableName = DateTableName,
            DateReferenceTableName = DateReferenceTableName,
            HolidaysEnabled = HolidaysEnabled,
            HolidaysTableName = HolidaysTableName,
            HolidaysDefinitionTableName = HolidaysDefinitionTableName,
            TimeIntelligenceEnabled = TimeIntelligenceEnabled,
        };

        return configuration.WithScan(ScanMode, ScanColumns);
    }
}
