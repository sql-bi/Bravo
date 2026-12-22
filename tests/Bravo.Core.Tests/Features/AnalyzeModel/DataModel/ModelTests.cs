using Bravo.Core.Features.AnalyzeModel;
using Bravo.Core.Features.AnalyzeModel.DataModel;
using Xunit;

namespace Bravo.Core.Tests.Features.AnalyzeModel.DataModel;

public sealed class ModelTests
{
    [Fact]
    public void Constructor_ReadsTablesAndColumns()
    {
        var daxModel = new Dax.Metadata.Model();
        var daxTable = AddTable(daxModel, "Sales", rowCount: 1000);
        var daxColumn = AddColumn(daxTable, "Amount", isReferenced: true);
        daxColumn.DataType = "Decimal";
        daxColumn.ColumnCardinality = 500;

        var model = new Model(daxModel);

        var table = Assert.Single(model.Tables);
        Assert.Same(model, table.Model);
        Assert.Equal("Sales", table.Name);
        Assert.Equal(1000, table.RowCount);
        var column = Assert.Single(table.Columns);
        Assert.Same(table, column.Table);
        Assert.Equal("Amount", column.Name);
        Assert.Equal(DataType.Decimal, column.DataType);
        Assert.Equal(500, column.Cardinality);
        Assert.True(column.IsReferenced);
    }

    [Fact]
    public void TotalSize_IncludesDataDictionaryAndHierarchiesOfColumn()
    {
        var daxModel = new Dax.Metadata.Model();
        var daxTable = AddTable(daxModel, "Sales");
        var daxPartition = new Dax.Metadata.Partition(daxTable);
        daxTable.Partitions.Add(daxPartition);
        var daxColumn = AddColumn(daxTable, "Amount", dictionarySize: 4000);
        daxColumn.ColumnSegments.Add(new Dax.Metadata.ColumnSegment(daxColumn, daxPartition) { UsedSize = 2000 });
        daxColumn.ColumnHierarchies.Add(new Dax.Metadata.ColumnHierarchy(daxColumn) { UsedSize = 100 });

        var model = new Model(daxModel);

        var column = Assert.Single(Assert.Single(model.Tables).Columns);
        Assert.Equal(6100, column.TotalSize);
    }

    [Theory]
    [InlineData(true, false, false)]
    [InlineData(false, true, false)]
    [InlineData(false, false, true)]
    public void Constructor_LeavesOutTablesThatPowerBIDesktopAdds(
        bool isPrivate,
        bool isLocalDateTable,
        bool isTemplateDateTable)
    {
        var daxModel = new Dax.Metadata.Model();
        AddColumn(AddTable(daxModel, "Sales"), "Amount");
        var daxTable = AddTable(daxModel, "LocalDateTable");
        daxTable.IsPrivate = isPrivate;
        daxTable.IsLocalDateTable = isLocalDateTable;
        daxTable.IsTemplateDateTable = isTemplateDateTable;
        AddColumn(daxTable, "Date");

        var model = new Model(daxModel);

        var table = Assert.Single(model.Tables);
        Assert.Equal("Sales", table.Name);
    }

    [Fact]
    public void Constructor_LeavesOutRowNumberColumns()
    {
        var daxModel = new Dax.Metadata.Model();
        var daxTable = AddTable(daxModel, "Sales");
        AddColumn(daxTable, "Amount");
        AddColumn(daxTable, "RowNumber-2662979B-1795-4F74-8F37-6A1BA8059B61").IsRowNumber = true;

        var model = new Model(daxModel);

        var column = Assert.Single(Assert.Single(model.Tables).Columns);
        Assert.Equal("Amount", column.Name);
    }

    [Fact]
    public void Constructor_CountsAndAddsUpColumnsOfAnalyzedTables()
    {
        var daxModel = new Dax.Metadata.Model();
        var sales = AddTable(daxModel, "Sales");
        AddColumn(sales, "Amount", dictionarySize: 1000, isReferenced: true);
        AddColumn(sales, "Notes", dictionarySize: 2000, isReferenced: false);
        AddColumn(sales, "RowNumber", dictionarySize: 4000).IsRowNumber = true;
        var customer = AddTable(daxModel, "Customer");
        AddColumn(customer, "Name", dictionarySize: 8000, isReferenced: false);
        var localDateTable = AddTable(daxModel, "LocalDateTable");
        localDateTable.IsLocalDateTable = true;
        AddColumn(localDateTable, "Date", dictionarySize: 16000, isReferenced: false);

        var model = new Model(daxModel);

        Assert.Equal(11000, model.TotalSize);
        Assert.Equal(3, model.ColumnCount);
        Assert.Equal(2, model.UnreferencedColumnCount);
    }

    [Fact]
    public void Weight_IsShareOfModelSize()
    {
        var daxModel = new Dax.Metadata.Model();
        var daxTable = AddTable(daxModel, "Sales");
        AddColumn(daxTable, "Amount", dictionarySize: 1000);
        AddColumn(daxTable, "Notes", dictionarySize: 3000);

        var model = new Model(daxModel);

        var columns = Assert.Single(model.Tables).Columns;
        Assert.Equal(0.25, columns[0].Weight);
        Assert.Equal(0.75, columns[1].Weight);
    }

    [Fact]
    public void Weight_IsZeroWhenModelHasNoSize()
    {
        var daxModel = new Dax.Metadata.Model();
        AddColumn(AddTable(daxModel, "Sales"), "Amount", dictionarySize: 0);

        var model = new Model(daxModel);

        var column = Assert.Single(Assert.Single(model.Tables).Columns);
        Assert.Equal(0, column.Weight);
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("Currency")]
    [InlineData("6")]
    [InlineData("String, Int64")]
    public void DataType_IsUnknownForNameThatIsNotDataType(string? name)
    {
        var daxModel = new Dax.Metadata.Model();
        AddColumn(AddTable(daxModel, "Sales"), "Amount").DataType = name;

        var model = new Model(daxModel);

        var column = Assert.Single(Assert.Single(model.Tables).Columns);
        Assert.Equal(DataType.Unknown, column.DataType);
    }

    [Fact]
    public void Constructor_ThrowsForTableWithoutName()
    {
        var daxModel = new Dax.Metadata.Model();
        AddTable(daxModel, "Sales").TableName = null;

        var exception = Assert.Throws<AnalyzeModelException>(() => new Model(daxModel));

        Assert.Equal(AnalyzeModelError.InvalidVpaxFile, exception.Error);
    }

    [Fact]
    public void Constructor_ThrowsForColumnWithoutName()
    {
        var daxModel = new Dax.Metadata.Model();
        AddColumn(AddTable(daxModel, "Sales"), "Amount").ColumnName = null;

        var exception = Assert.Throws<AnalyzeModelException>(() => new Model(daxModel));

        Assert.Equal(AnalyzeModelError.InvalidVpaxFile, exception.Error);
    }

    private static Dax.Metadata.Table AddTable(Dax.Metadata.Model daxModel, string name, long rowCount = 0)
    {
        var daxTable = new Dax.Metadata.Table(daxModel)
        {
            TableName = new Dax.Metadata.DaxName(name),
            RowsCount = rowCount,
        };
        daxModel.Tables.Add(daxTable);

        return daxTable;
    }

    private static Dax.Metadata.Column AddColumn(
        Dax.Metadata.Table daxTable,
        string name,
        long dictionarySize = 0,
        bool isReferenced = false)
    {
        var daxColumn = new Dax.Metadata.Column(daxTable)
        {
            ColumnName = new Dax.Metadata.DaxName(name),
            DataType = "String",
            DictionarySize = dictionarySize,
            IsReferenced = isReferenced,
        };
        daxTable.Columns.Add(daxColumn);

        return daxColumn;
    }
}
