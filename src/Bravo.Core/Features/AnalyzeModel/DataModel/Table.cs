using System.Collections.ObjectModel;
using System.Linq;

namespace Bravo.Core.Features.AnalyzeModel.DataModel;

internal sealed class Table
{
    internal Table(Model model, Dax.Metadata.Table daxTable)
    {
        Model = model;
        Name = daxTable.TableName?.Name ?? throw new AnalyzeModelException(
            AnalyzeModelError.InvalidVpaxFile,
            "A table in the file has no name.");
        RowCount = daxTable.RowsCount;
        Columns = new ReadOnlyCollection<Column>([.. daxTable.Columns.Where(IsAnalyzed).Select(CreateColumn)]);
    }

    public Model Model { get; }

    public string Name { get; }

    public long RowCount { get; }

    public ReadOnlyCollection<Column> Columns { get; }

    /// <summary>
    /// Leaves out the row-number column that the engine adds to every table, which the user never sees.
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
