using System;
using System.Collections.Generic;
using System.Globalization;

namespace Bravo.Core.Features.ManageDates;

/// <summary>
/// Represents the options that only some templates have. An option is <see langword="null"/> if the template doesn't
/// have it, or has a DAX expression that isn't a simple value. As in Bravo 1.x, the types of the days are different: an
/// expression without quotation marks becomes text.
/// </summary>
internal sealed record DateDefaults
{
    private const string FirstDayOfWeekVariable = "__FirstDayOfWeek";
    private const string FirstFiscalMonthVariable = "__FirstFiscalMonth";
    private const string MonthsInYearVariable = "__MonthsInYear";
    private const string NonWorkingDayTypeVariable = "__NonWorkingDayType";
    private const string QuarterWeekTypeVariable = "__QuarterWeekType";
    private const string TypeStartFiscalYearVariable = "__TypeStartFiscalYear";
    private const string WeeklyTypeVariable = "__WeeklyType";
    private const string WorkingDayTypeVariable = "__WorkingDayType";

    public int? FirstFiscalMonth { get; init; }

    public DayOfWeek? FirstDayOfWeek { get; init; }

    public TypeStartFiscalYear? TypeStartFiscalYear { get; init; }

    public QuarterWeekType? QuarterWeekType { get; init; }

    public WeeklyType? WeeklyType { get; init; }

    /// <summary>
    /// Gets the number of months in a year. The page doesn't show this option or the next two.
    /// </summary>
    public int? MonthsInYear { get; init; }

    public string? WorkingDayType { get; init; }

    public string? NonWorkingDayType { get; init; }

    /// <summary>
    /// Creates the options that a new calendar starts from. As in Bravo 1.x, the year starts in January and the week on
    /// the first day in the user's regional format, whatever the template says.
    /// </summary>
    public static DateDefaults FromVariables(Dictionary<string, string> variables)
    {
        return new DateDefaults
        {
            FirstFiscalMonth = ParseNumber(FirstFiscalMonthVariable) is null ? null : 1,
            FirstDayOfWeek = ParseEnum<DayOfWeek>(GetExpression(FirstDayOfWeekVariable)) is null
                ? null
                : CultureInfo.CurrentCulture.DateTimeFormat.FirstDayOfWeek,
            TypeStartFiscalYear = ParseEnum<TypeStartFiscalYear>(GetExpression(TypeStartFiscalYearVariable)),
            QuarterWeekType = ParseEnum<QuarterWeekType>(ParseText(QuarterWeekTypeVariable)),
            WeeklyType = ParseEnum<WeeklyType>(ParseText(WeeklyTypeVariable)),
            MonthsInYear = ParseNumber(MonthsInYearVariable),
            WorkingDayType = ParseText(WorkingDayTypeVariable),
            NonWorkingDayType = ParseText(NonWorkingDayTypeVariable),
        };

        string? GetExpression(string name)
        {
            return variables.GetValueOrDefault(name);
        }

        int? ParseNumber(string name)
        {
            return int.TryParse(GetExpression(name), CultureInfo.InvariantCulture, out var number) ? number : null;
        }

        // These variables are DAX strings, with quotation marks.
        string? ParseText(string name)
        {
            var expression = GetExpression(name);

            return expression is ['"', .. var text, '"'] ? text : expression;
        }
    }

    /// <summary>
    /// Returns a copy of the options that takes the missing ones from others.
    /// </summary>
    public DateDefaults WithMissingOptions(DateDefaults options)
    {
        return new DateDefaults
        {
            FirstFiscalMonth = FirstFiscalMonth ?? options.FirstFiscalMonth,
            FirstDayOfWeek = FirstDayOfWeek ?? options.FirstDayOfWeek,
            TypeStartFiscalYear = TypeStartFiscalYear ?? options.TypeStartFiscalYear,
            QuarterWeekType = QuarterWeekType ?? options.QuarterWeekType,
            WeeklyType = WeeklyType ?? options.WeeklyType,
            MonthsInYear = MonthsInYear ?? options.MonthsInYear,
            WorkingDayType = WorkingDayType ?? options.WorkingDayType,
            NonWorkingDayType = NonWorkingDayType ?? options.NonWorkingDayType,
        };
    }

    /// <summary>
    /// Sets the DAX variables of a template. It leaves out the variables that the template doesn't have, because the
    /// library refuses them.
    /// </summary>
    public void CopyTo(Dictionary<string, string> variables)
    {
        Set(FirstFiscalMonthVariable, FirstFiscalMonth?.ToString(CultureInfo.InvariantCulture));
        Set(FirstDayOfWeekVariable, FirstDayOfWeek?.ToString("D"));
        Set(TypeStartFiscalYearVariable, TypeStartFiscalYear?.ToString("D"));
        Set(MonthsInYearVariable, MonthsInYear?.ToString(CultureInfo.InvariantCulture));
        SetText(QuarterWeekTypeVariable, QuarterWeekType?.ToString("D"));
        SetText(WeeklyTypeVariable, WeeklyType?.ToString());
        SetText(WorkingDayTypeVariable, WorkingDayType);
        SetText(NonWorkingDayTypeVariable, NonWorkingDayType);

        void SetText(string name, string? text)
        {
            Set(name, text is null ? null : $"\"{text}\"");
        }

        void Set(string name, string? expression)
        {
            if (expression is not null && variables.ContainsKey(name))
            {
                variables[name] = expression;
            }
        }
    }

    private static TEnum? ParseEnum<TEnum>(string? text)
        where TEnum : struct, Enum
    {
        return Enum.TryParse<TEnum>(text, ignoreCase: true, out var value) ? value : null;
    }
}
