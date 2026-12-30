using Bravo.Core.PowerBI.Service;

namespace Bravo.Host.DataModel;

internal sealed record ServiceTableInfo(string Name, long RowCount, bool IsDateTable, bool HasColumns)
{
    public ServiceTableInfo(ServiceTable table)
        : this(table.Name, table.RowCount, table.IsDateTable, table.HasColumns)
    {
    }
}
