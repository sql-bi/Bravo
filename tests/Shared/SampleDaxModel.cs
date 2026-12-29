using Dax.Metadata;

namespace Bravo.Tests.Shared;

/// <summary>
/// A small VertiPaq Analyzer model: a Sales table with a column that something refers to, one that nothing does, and
/// three measures. The second measure is hidden, and Manage Dates created the third one.
/// </summary>
internal static class SampleDaxModel
{
    public static Model Create()
    {
        var model = new Model
        {
            CompatibilityLevel = 1600,
            Culture = "en-US",
            ModelName = new DaxName("Contoso"),
            ServerName = new DaxName("localhost:50000"),
        };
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
        var totalAmount = CreateMeasure(table, "Total Amount", "SUM(Sales[Amount])");
        totalAmount.DisplayFolder = new DaxNote("Totals");
        table.Measures.Add(totalAmount);
        var hiddenMeasure = CreateMeasure(table, "Average Amount", "AVERAGE ( Sales[Amount] )");
        hiddenMeasure.IsHidden = true;
        table.Measures.Add(hiddenMeasure);
        table.Measures.Add(CreateMeasure(table, "YTD Amount", "TOTALYTD([Total Amount],Sales[Order Date])"));
        model.Tables.Add(table);

        return model;
    }

    private static Measure CreateMeasure(Table table, string name, string expression)
    {
        return new Measure
        {
            Table = table,
            MeasureName = new DaxName(name),
            MeasureExpression = new DaxExpression(expression),
        };
    }
}
