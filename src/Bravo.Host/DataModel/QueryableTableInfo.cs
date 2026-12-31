using Bravo.Core.AnalysisServices;

namespace Bravo.Host.DataModel;

internal sealed record QueryableTableInfo(string Name, long RowCount, bool IsDateTable, bool HasColumns)
{
    public QueryableTableInfo(QueryableTable table)
        : this(table.Name, table.RowCount, table.IsDateTable, table.HasColumns)
    {
    }
}
