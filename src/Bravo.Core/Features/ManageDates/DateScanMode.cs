namespace Bravo.Core.Features.ManageDates;

/// <summary>
/// Specifies which columns determine the first and the last year of the calendar.
/// </summary>
internal enum DateScanMode
{
    Full,
    SelectedColumns,
    ActiveRelationships,
    InactiveRelationships,
}
