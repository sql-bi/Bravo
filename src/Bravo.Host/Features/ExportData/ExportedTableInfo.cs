using Bravo.Core.Features.ExportData;

namespace Bravo.Host.Features.ExportData;

internal sealed record ExportedTableInfo(string Name, long RowCount)
{
    public ExportedTableInfo(ExportedTable table)
        : this(table.Name, table.RowCount)
    {
    }
}
