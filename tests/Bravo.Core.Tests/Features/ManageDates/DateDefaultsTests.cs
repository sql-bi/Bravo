using System;
using System.Collections.Generic;
using System.Globalization;
using Bravo.Core.Features.ManageDates;
using Xunit;

namespace Bravo.Core.Tests.Features.ManageDates;

/// <summary>
/// The expected values are those of Bravo 1.0.14, whose original code read the same variables.
/// </summary>
public sealed class DateDefaultsTests
{
    [Theory]
    [InlineData("__FirstFiscalMonth", "7", "1")]
    [InlineData("__FirstFiscalMonth", "MONTH ( DATE ( 2020, 4, 1 ) )", null)]
    [InlineData("__FirstFiscalMonth", "", null)]
    [InlineData("__MonthsInYear", "13", "13")]
    [InlineData("__MonthsInYear", "\"13\"", null)]
    [InlineData("__QuarterWeekType", "\"454\"", "454")]
    [InlineData("__QuarterWeekType", "\"Weekly445\"", "445")]
    [InlineData("__QuarterWeekType", "\"455\"", "455")]
    [InlineData("__QuarterWeekType", "\"4-4-5\"", null)]
    [InlineData("__QuarterWeekType", " \"454\" ", null)]
    [InlineData("__TypeStartFiscalYear", "0", "0")]
    [InlineData("__TypeStartFiscalYear", "5", "5")]
    [InlineData("__TypeStartFiscalYear", "\"LastDayOfFiscalYear\"", null)]
    [InlineData("__WeeklyType", "\"nearest\"", "1")]
    [InlineData("__WeeklyType", "\"Custom\"", null)]
    [InlineData("__WorkingDayType", "\"Laborable\"", "Laborable")]
    [InlineData("__WorkingDayType", "\"a\" & \"b\"", "a\" & \"b")]
    [InlineData("__NonWorkingDayType", "UNICHAR ( 10003 )", "UNICHAR ( 10003 )")]
    public void FromVariables_ReadsOnlySimpleValues(string name, string expression, string? expectedValue)
    {
        var defaults = DateDefaults.FromVariables(new Dictionary<string, string> { [name] = expression });

        object? value = name switch
        {
            "__FirstFiscalMonth" => defaults.FirstFiscalMonth,
            "__MonthsInYear" => defaults.MonthsInYear,
            "__QuarterWeekType" => (int?)defaults.QuarterWeekType,
            "__TypeStartFiscalYear" => (int?)defaults.TypeStartFiscalYear,
            "__WeeklyType" => (int?)defaults.WeeklyType,
            "__WorkingDayType" => defaults.WorkingDayType,
            "__NonWorkingDayType" => defaults.NonWorkingDayType,
            _ => throw new ArgumentException("Unknown variable.", nameof(name)),
        };
        Assert.Equal(expectedValue, Convert.ToString(value, CultureInfo.InvariantCulture) is { Length: > 0 } text
            ? text
            : null);
    }

    /// <summary>
    /// A variable that isn't a simple value keeps its expression, which the author of the template wrote in DAX. As in
    /// Bravo 1.x, only the types of the days become text.
    /// </summary>
    [Fact]
    public void CopyTo_KeepsExpressionsThatAreNotSimpleValues()
    {
        var variables = new Dictionary<string, string>
        {
            ["__FirstDayOfWeek"] = "WEEKDAY ( TODAY() )",
            ["__FirstFiscalMonth"] = "MONTH ( TODAY() )",
            ["__QuarterWeekType"] = "\"4-4-5\"",
            ["__WorkingDayType"] = "UNICHAR ( 10003 )",
            ["__Own"] = "1",
        };
        var expected = new Dictionary<string, string>(variables)
        {
            ["__WorkingDayType"] = "\"UNICHAR ( 10003 )\"",
        };

        DateDefaults.FromVariables(variables).CopyTo(variables);

        Assert.Equal(expected, variables);
    }

    [Fact]
    public void CopyTo_WritesVariablesAsDax()
    {
        var variables = new Dictionary<string, string>
        {
            ["__FirstDayOfWeek"] = "",
            ["__MonthsInYear"] = "",
            ["__WeeklyType"] = "",
            ["__WorkingDayType"] = "",
        };

        var defaults = new DateDefaults
        {
            FirstDayOfWeek = DayOfWeek.Monday,
            FirstFiscalMonth = 7,
            MonthsInYear = 13,
            WeeklyType = WeeklyType.Nearest,
            WorkingDayType = "Laborable",
        };
        defaults.CopyTo(variables);

        // The template doesn't have the fiscal month.
        var expected = new Dictionary<string, string>
        {
            ["__FirstDayOfWeek"] = "1",
            ["__MonthsInYear"] = "13",
            ["__WeeklyType"] = "\"Nearest\"",
            ["__WorkingDayType"] = "\"Laborable\"",
        };
        Assert.Equal(expected, variables);
    }
}
