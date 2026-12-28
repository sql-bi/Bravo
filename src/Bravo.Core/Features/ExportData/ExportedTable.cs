namespace Bravo.Core.Features.ExportData;

/// <summary>
/// Represents a table and how many of its rows have been exported.
/// </summary>
internal sealed record ExportedTable(string Name, long RowCount)
{
    /// <summary>
    /// Gets a value indicating whether the table has more rows than the ones that have been exported.
    /// </summary>
    public bool RowsTruncated { get; init; }

    /// <summary>
    /// Gets a value indicating whether any text was too long and has been cut.
    /// </summary>
    public bool TextTruncated { get; init; }
}
