using System.Collections.Generic;
using System.IO;
using System.Linq;

namespace Bravo.Core.DataModel;

internal sealed class Table
{
    internal Table(Model model, Dax.Metadata.Table daxTable)
    {
        Model = model;
        Name = daxTable.TableName?.Name ?? throw new InvalidDataException("A table of the model has no name.");
        RowCount = daxTable.RowsCount;
        TotalSize = daxTable.TableSize;
        IsHidden = daxTable.IsHidden;
        IsDateTable = daxTable.IsDateTable ?? false;
        IsQueryable = daxTable.Columns.All(IsReadable);
        Columns = [.. daxTable.Columns.Where(IsAnalyzed).Select(CreateColumn)];
    }

    public Model Model { get; }

    public string Name { get; }

    public long RowCount { get; }

    /// <summary>
    /// Gets the size in bytes of the table's columns, hierarchies and relationships.
    /// </summary>
    public long TotalSize { get; }

    public bool IsHidden { get; }

    public bool IsDateTable { get; }

    /// <summary>
    /// Gets a value indicating whether the engine can return the rows. It refuses if a calculated column has an error
    /// or hasn't been calculated yet.
    /// </summary>
    public bool IsQueryable { get; }

    public IReadOnlyList<Column> Columns { get; }

    private static bool IsReadable(Dax.Metadata.Column daxColumn)
    {
        // Old VPAX files don't have the state.
        return daxColumn.State is null or "Ready" or "NoData";
    }

    /// <summary>
    /// Determines whether the user can see a column. The engine adds a hidden row-number column to every table.
    /// </summary>
    private static bool IsAnalyzed(Dax.Metadata.Column daxColumn)
    {
        return !daxColumn.IsRowNumber;
    }

    private Column CreateColumn(Dax.Metadata.Column daxColumn)
    {
        return new Column(this, daxColumn);
    }
}
