using Dax.Metadata;

namespace Bravo.Tests.Shared;

/// <summary>
/// A small VertiPaq Analyzer model: a Sales table with a column that something refers to and one that nothing does.
/// </summary>
internal static class SampleDaxModel
{
    public static Model Create()
    {
        var model = new Model();
        var table = new Table(model)
        {
            TableName = new DaxName("Sales"),
            RowsCount = 1000,
        };
        table.Columns.Add(new Column(table)
        {
            ColumnName = new DaxName("Amount"),
            DataType = "Decimal",
            ColumnCardinality = 500,
            DictionarySize = 3000,
            IsReferenced = true,
        });
        table.Columns.Add(new Column(table)
        {
            ColumnName = new DaxName("Order Date"),
            DataType = "DateTime",
            ColumnCardinality = 365,
            DictionarySize = 1000,
            IsReferenced = false,
        });
        model.Tables.Add(table);

        return model;
    }
}
