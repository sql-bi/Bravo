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

    /// <summary>
    /// A mode that only a custom template can set: a combination of the others, or no scan and a fixed range of years.
    /// The page shows it as a full scan, and the model keeps it until the user chooses another mode.
    /// </summary>
    Custom,
}
