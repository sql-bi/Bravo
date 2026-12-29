namespace Bravo.Core.Features.ManageDates;

/// <summary>
/// Specifies on which week the fiscal year of a weekly calendar ends. Models store the numbers, so never change them.
/// </summary>
internal enum WeeklyType
{
    /// <summary>
    /// The last week that ends within the last month of the year.
    /// </summary>
    Last = 0,

    /// <summary>
    /// The week that ends closest to the last day of the year, which can be in the next one.
    /// </summary>
    Nearest = 1,
}
