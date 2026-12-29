using System;
using System.IO;

namespace Bravo.Core.DataModel;

internal sealed class Column
{
    internal Column(Table table, Dax.Metadata.Column daxColumn)
    {
        Table = table;
        Name = daxColumn.ColumnName?.Name ?? throw new InvalidDataException("A column of the model has no name.");
        DataType = ParseDataType(daxColumn.DataType);
        Cardinality = daxColumn.ColumnCardinality;
        TotalSize = daxColumn.TotalSize;
        IsHidden = daxColumn.IsHidden;
        IsReferenced = daxColumn.IsReferenced;
    }

    public Table Table { get; }

    public string Name { get; }

    public DataType DataType { get; }

    public long Cardinality { get; }

    public long TotalSize { get; }

    public bool IsHidden { get; }

    public bool IsReferenced { get; }

    /// <summary>
    /// Gets the share of the model's total size that this column takes, from 0 to 1.
    /// </summary>
    public double Weight
    {
        get
        {
            var modelSize = Table.Model.TotalSize;
            // A Direct Lake model whose columns aren't loaded in memory has no size at all.
            if (modelSize == 0)
            {
                return 0;
            }

            return (double)TotalSize / modelSize;
        }
    }

    private static DataType ParseDataType(string? name)
    {
        // Enum.TryParse alone would also accept a number or a list of names.
        if (name is null || !Enum.IsDefined(typeof(DataType), name))
        {
            return DataType.Unknown;
        }

        return Enum.Parse<DataType>(name);
    }
}
