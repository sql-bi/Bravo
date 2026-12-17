using Bravo.Core.Features.AnalyzeModel.DataModel;

namespace Bravo.Host.Features.AnalyzeModel;

internal sealed record ColumnInfo(
    string Name,
    DataType DataType,
    long Cardinality,
    long TotalSize,
    double Weight,
    bool IsReferenced)
{
    public ColumnInfo(Column column)
        : this(column.Name, column.DataType, column.Cardinality, column.TotalSize, column.Weight, column.IsReferenced)
    {
    }
}
