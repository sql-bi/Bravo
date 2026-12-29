using System.Collections.Generic;
using System.Linq;
using Bravo.Core.DataModel;

namespace Bravo.Host.DataModel;

internal sealed record TableInfo(
    string Name,
    long RowCount,
    long TotalSize,
    bool IsHidden,
    bool IsDateTable,
    bool IsCreatedByManageDates,
    bool IsQueryable,
    IReadOnlyList<ColumnInfo> Columns)
{
    public TableInfo(Table table)
        : this(
            table.Name,
            table.RowCount,
            table.TotalSize,
            table.IsHidden,
            table.IsDateTable,
            table.IsCreatedByManageDates,
            table.IsQueryable,
            [.. table.Columns.Select(column => new ColumnInfo(column))])
    {
    }
}
