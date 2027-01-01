using System;
using System.Text.Json.Serialization;
using Bravo.Core.Features.ManageDates;

namespace Bravo.Host.Features.ManageDates;

/// <summary>
/// Represents the options that only some templates have. The page shows only the ones that have a value.
/// </summary>
[method: JsonConstructor]
internal sealed record DateDefaultsInfo(
    int? FirstFiscalMonth = null,
    DayOfWeek? FirstDayOfWeek = null,
    TypeStartFiscalYear? TypeStartFiscalYear = null,
    QuarterWeekType? QuarterWeekType = null,
    WeeklyType? WeeklyType = null)
{
    public DateDefaultsInfo(DateDefaults defaults)
        : this(
            defaults.FirstFiscalMonth,
            defaults.FirstDayOfWeek?.KnownValue,
            defaults.TypeStartFiscalYear?.KnownValue,
            defaults.QuarterWeekType?.KnownValue,
            defaults.WeeklyType?.KnownValue)
    {
    }

    public DateDefaults ToDateDefaults()
    {
        return new DateDefaults
        {
            FirstFiscalMonth = FirstFiscalMonth,
            FirstDayOfWeek = FirstDayOfWeek,
            TypeStartFiscalYear = TypeStartFiscalYear,
            QuarterWeekType = QuarterWeekType,
            WeeklyType = WeeklyType,
        };
    }
}
