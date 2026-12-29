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
    /// A combination of the other modes, which only a custom template can set. The page shows it as a full scan, and
    /// it stays in the model until the user chooses another mode.
    /// </summary>
    Combined,
}
