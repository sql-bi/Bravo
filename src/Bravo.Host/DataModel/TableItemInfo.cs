using Bravo.Core.AnalysisServices;

namespace Bravo.Host.DataModel;

internal sealed record TableItemInfo(string Name, long RowCount, bool IsDateTable, bool HasColumns)
{
    public TableItemInfo(TableItem table)
        : this(table.Name, table.RowCount, table.IsDateTable, table.HasColumns)
    {
    }
}
