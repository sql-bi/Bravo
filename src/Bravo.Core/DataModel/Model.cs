using System.Collections.Generic;
using System.Linq;
using Bravo.Core.Vpax;

namespace Bravo.Core.DataModel;

internal sealed class Model
{
    internal Model(Dax.Metadata.Model daxModel)
    {
        Tables = [.. daxModel.Tables.Where(IsAnalyzed).Select(CreateTable)];
        var columns = Tables.SelectMany(table => table.Columns).ToList();
        TotalSize = columns.Sum(column => column.TotalSize);
        ColumnCount = columns.Count;
        UnreferencedColumnCount = columns.Count(column => !column.IsReferenced);
        IsObfuscated = daxModel.IsObfuscated;
    }

    public IReadOnlyList<Table> Tables { get; }

    public long TotalSize { get; }

    public int ColumnCount { get; }

    public int UnreferencedColumnCount { get; }

    public bool IsObfuscated { get; }

    /// <summary>
    /// Determines whether the user designed a table. Power BI Desktop adds the others by itself: private tables, and
    /// the date tables of the auto date/time option.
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
