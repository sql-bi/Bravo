namespace Bravo.Core.Features.ManageDates;

/// <summary>
/// Specifies whether Manage Dates can create a table with a given name.
/// </summary>
internal enum TableNameStatus
{
    Available,

    /// <summary>
    /// A calculated table has the name, and Manage Dates replaces it, whoever created it.
    /// </summary>
    Replaceable,

    /// <summary>
    /// A table that isn't calculated has the name.
    /// </summary>
    Taken,

    /// <summary>
    /// The name is blank or has control characters.
    /// </summary>
    Invalid,
}
