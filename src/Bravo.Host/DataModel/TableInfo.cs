using System.Collections.Generic;
using System.Linq;
using Bravo.Core.DataModel;

namespace Bravo.Host.DataModel;

internal sealed record TableInfo(string Name, long RowCount, IReadOnlyList<ColumnInfo> Columns)
{
    public TableInfo(Table table)
        : this(table.Name, table.RowCount, [.. table.Columns.Select(column => new ColumnInfo(column))])
    {
    }
}
