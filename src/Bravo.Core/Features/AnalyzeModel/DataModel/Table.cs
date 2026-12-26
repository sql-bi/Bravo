using System.Collections.Generic;
using System.IO;
using System.Linq;

namespace Bravo.Core.Features.AnalyzeModel.DataModel;

internal sealed class Table
{
    internal Table(Model model, Dax.Metadata.Table daxTable)
    {
        Model = model;
        Name = daxTable.TableName?.Name ?? throw new InvalidDataException("A table of the model has no name.");
        RowCount = daxTable.RowsCount;
        Columns = [.. daxTable.Columns.Where(IsAnalyzed).Select(CreateColumn)];
    }

    public Model Model { get; }

    public string Name { get; }

    public long RowCount { get; }

    public IReadOnlyList<Column> Columns { get; }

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
