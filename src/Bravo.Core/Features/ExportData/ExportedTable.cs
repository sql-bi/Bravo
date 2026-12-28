namespace Bravo.Core.Features.ExportData;

/// <summary>
/// Represents a table and how many of its rows have been exported.
/// </summary>
internal sealed record ExportedTable(string Name, long RowCount);
