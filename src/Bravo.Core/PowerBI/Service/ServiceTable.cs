namespace Bravo.Core.PowerBI.Service;

/// <summary>
/// Represents a table of a semantic model whose definition the user can't read.
/// </summary>
/// <param name="Name">The name of the table.</param>
/// <param name="RowCount">The number of rows that the engine reports.</param>
/// <param name="IsDateTable">Whether the model marks it as a date table.</param>
/// <param name="HasColumns">Whether the user can see any of its columns. If not, there's no data to read.</param>
internal sealed record ServiceTable(string Name, long RowCount, bool IsDateTable, bool HasColumns);
