using Bravo.Core.DataModel;

namespace Bravo.Host.DataModel;

internal sealed record ColumnInfo(
    string Name,
    DataType DataType,
    long Cardinality,
    long TotalSize,
    double Weight,
    bool IsHidden,
    bool IsReferenced)
{
    public ColumnInfo(Column column)
        : this(
            column.Name,
            column.DataType,
            column.Cardinality,
            column.TotalSize,
            column.Weight,
            column.IsHidden,
            column.IsReferenced)
    {
    }
}
