using System.Collections.ObjectModel;
using System.Linq;

namespace Bravo.Core.Features.AnalyzeModel.DataModel;

internal sealed class Model
{
    internal Model(Dax.Metadata.Model daxModel)
    {
        Tables = new ReadOnlyCollection<Table>([.. daxModel.Tables.Where(IsAnalyzed).Select(CreateTable)]);
        var columns = Tables.SelectMany(table => table.Columns).ToList();
        TotalSize = columns.Sum(column => column.TotalSize);
        ColumnCount = columns.Count;
        UnreferencedColumnCount = columns.Count(column => !column.IsReferenced);
    }

    public ReadOnlyCollection<Table> Tables { get; }

    public long TotalSize { get; }

    public int ColumnCount { get; }

    public int UnreferencedColumnCount { get; }

    /// <summary>
    /// Leaves out the tables that Power BI Desktop adds by itself: private tables and the date tables of the auto
    /// date/time option. The user didn't design them and can't change them.
    /// </summary>
    private static bool IsAnalyzed(Dax.Metadata.Table daxTable)
    {
        return !daxTable.IsPrivate && !daxTable.IsLocalDateTable && !daxTable.IsTemplateDateTable;
    }

    private Table CreateTable(Dax.Metadata.Table daxTable)
    {
        return new Table(this, daxTable);
    }
}
