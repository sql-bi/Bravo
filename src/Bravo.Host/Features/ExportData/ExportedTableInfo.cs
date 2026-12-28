using Bravo.Core.Features.ExportData;

namespace Bravo.Host.Features.ExportData;

internal sealed record ExportedTableInfo(string Name, long RowCount, bool RowsTruncated, bool TextTruncated)
{
    public ExportedTableInfo(ExportedTable table)
        : this(table.Name, table.RowCount, table.RowsTruncated, table.TextTruncated)
    {
    }
}
