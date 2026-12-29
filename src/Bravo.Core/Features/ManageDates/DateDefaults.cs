using System;
using System.Collections.Generic;
using System.Globalization;

namespace Bravo.Core.Features.ManageDates;

/// <summary>
/// Represents the options that only some templates have. An option is <see langword="null"/> if the template doesn't
/// have it.
/// </summary>
internal sealed record DateDefaults
{
    private const string FirstDayOfWeekVariable = "__FirstDayOfWeek";
    private const string FirstFiscalMonthVariable = "__FirstFiscalMonth";
    private const string QuarterWeekTypeVariable = "__QuarterWeekType";
    private const string TypeStartFiscalYearVariable = "__TypeStartFiscalYear";
    private const string WeeklyTypeVariable = "__WeeklyType";

    public int? FirstFiscalMonth { get; init; }

    public DayOfWeek? FirstDayOfWeek { get; init; }

    public TypeStartFiscalYear? TypeStartFiscalYear { get; init; }

    public QuarterWeekType? QuarterWeekType { get; init; }

    public WeeklyType? WeeklyType { get; init; }

    /// <summary>
    /// Creates the options that a new calendar starts from. As in Bravo 1.x, the year starts in January and the week on
    /// the first day in the user's regional format, whatever the template says.
    /// </summary>
    public static DateDefaults FromVariables(Dictionary<string, string> variables)
    {
        return new DateDefaults
        {
            FirstFiscalMonth = variables.ContainsKey(FirstFiscalMonthVariable) ? 1 : null,
            FirstDayOfWeek = variables.ContainsKey(FirstDayOfWeekVariable)
                ? CultureInfo.CurrentCulture.DateTimeFormat.FirstDayOfWeek
                : null,
            TypeStartFiscalYear = Parse<TypeStartFiscalYear>(variables, TypeStartFiscalYearVariable),
            QuarterWeekType = Parse<QuarterWeekType>(variables, QuarterWeekTypeVariable),
            WeeklyType = Parse<WeeklyType>(variables, WeeklyTypeVariable),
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
        // These two are DAX strings.
        Set(QuarterWeekTypeVariable, QuarterWeekType is null ? null : $"\"{QuarterWeekType:D}\"");
        Set(WeeklyTypeVariable, WeeklyType is null ? null : $"\"{WeeklyType}\"");

        void Set(string name, string? expression)
        {
            if (expression is not null && variables.ContainsKey(name))
            {
                variables[name] = expression;
            }
        }
    }

    private static TEnum? Parse<TEnum>(Dictionary<string, string> variables, string name)
        where TEnum : struct, Enum
    {
        return variables.TryGetValue(name, out var expression) ? Enum.Parse<TEnum>(expression.Trim('"')) : null;
    }
}
