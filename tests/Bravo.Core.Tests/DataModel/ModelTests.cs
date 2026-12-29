using System.IO;
using Bravo.Core.DataModel;
using Bravo.Tests.Shared;
using Microsoft.AnalysisServices.Tabular;
using Xunit;
using DataType = Bravo.Core.DataModel.DataType;
using Model = Bravo.Core.DataModel.Model;
using ReadWriteMode = Microsoft.AnalysisServices.ReadWriteMode;

namespace Bravo.Core.Tests.DataModel;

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
        daxColumn.IsHidden = true;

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
        Assert.True(column.IsHidden);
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
        // Only the last two come from the auto date/time option.
        Assert.Equal(isLocalDateTable || isTemplateDateTable, model.HasAutoDateTables);
    }

    [Theory]
    [InlineData(null, true)]
    [InlineData("Ready", true)]
    [InlineData("NoData", true)]
    [InlineData("CalculationNeeded", false)]
    [InlineData("SemanticError", false)]
    [InlineData("EvaluationError", false)]
    [InlineData("DependencyError", false)]
    [InlineData("SyntaxError", false)]
    public void IsQueryable_DependsOnStateOfEveryColumn(string? state, bool isQueryable)
    {
        var daxModel = SampleDaxModel.Create();
        daxModel.Tables[0].Columns[0].State = "Ready";
        daxModel.Tables[0].Columns[1].State = state;

        var table = Assert.Single(new Model(daxModel).Tables);

        Assert.Equal(isQueryable, table.IsQueryable);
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

    [Theory]
    [InlineData(true, false, false)]
    [InlineData(false, true, false)]
    [InlineData(false, false, true)]
    [InlineData(false, false, false)]
    public void Measures_IncludesMeasuresOfEveryTable(
        bool isPrivate,
        bool isLocalDateTable,
        bool isTemplateDateTable)
    {
        var daxModel = new Dax.Metadata.Model();
        var totalAmount = AddMeasure(AddTable(daxModel, "Sales"), "Total Amount", "\nSUM ( Sales[Amount] )");
        totalAmount.DisplayFolder = new Dax.Metadata.DaxNote(@"Sales\Totals");
        var daxTable = AddTable(daxModel, "Internal");
        daxTable.IsHidden = true;
        daxTable.IsPrivate = isPrivate;
        daxTable.IsLocalDateTable = isLocalDateTable;
        daxTable.IsTemplateDateTable = isTemplateDateTable;
        AddMeasure(daxTable, "Rate", "0.22").IsHidden = true;

        var model = new Model(daxModel);

        Assert.Collection(
            model.Measures,
            measure =>
            {
                Assert.Equal("Total Amount", measure.Name);
                Assert.Equal("Sales", measure.TableName);
                Assert.Equal("SUM ( Sales[Amount] )", measure.Expression);
                Assert.Equal(@"Sales\Totals", measure.DisplayFolder);
                Assert.False(measure.IsHidden);
            },
            measure =>
            {
                Assert.Equal("Rate", measure.Name);
                Assert.Equal("Internal", measure.TableName);
                Assert.Equal("0.22", measure.Expression);
                Assert.Equal("", measure.DisplayFolder);
                Assert.True(measure.IsHidden);
            });
    }

    [Fact]
    public void Measures_IncludesMeasureWithoutExpression()
    {
        var daxModel = new Dax.Metadata.Model();
        AddMeasure(AddTable(daxModel, "Sales"), "Empty", expression: null);

        var model = new Model(daxModel);

        Assert.Equal("", Assert.Single(model.Measures).Expression);
    }

    [Fact]
    public void Measures_ReportsMeasuresOfManageDatesOnlyWithTabularDatabase()
    {
        var content = SampleVpaxFile.CreateContent();

        var model = new Model(content.DaxModel, content.TomDatabase);
        var modelOfVpaxFile = new Model(content.DaxModel);

        var measure = Assert.Single(model.Measures, measure => measure.IsCreatedByManageDates);
        Assert.Equal("YTD Amount", measure.Name);
        Assert.DoesNotContain(modelOfVpaxFile.Measures, measure => measure.IsCreatedByManageDates);
    }

    [Fact]
    public void Tables_ReportsTablesOfManageDatesOnlyWithTabularDatabase()
    {
        var content = SampleVpaxFile.CreateContent();
        content.TomDatabase.Model.Tables["Sales"].Annotations.Add(new Annotation
        {
            Name = "SQLBI_Template",
            Value = "Dates",
        });

        var model = new Model(content.DaxModel, content.TomDatabase);
        var modelOfVpaxFile = new Model(content.DaxModel);

        Assert.True(Assert.Single(model.Tables).IsCreatedByManageDates);
        Assert.False(Assert.Single(modelOfVpaxFile.Tables).IsCreatedByManageDates);
    }

    [Fact]
    public void Constructor_ThrowsForMeasureWithoutName()
    {
        var daxModel = new Dax.Metadata.Model();
        AddMeasure(AddTable(daxModel, "Sales"), "Total Amount", "1").MeasureName = null;

        Assert.Throws<InvalidDataException>(() => new Model(daxModel));
    }

    [Fact]
    public void Constructor_ReadsKindOfReport()
    {
        var daxModel = new Dax.Metadata.Model();
        var database = new Database("Sales");

        var model = new Model(daxModel, database);

        Assert.False(model.IsReadOnly);
        Assert.False(model.IsForReportServer);

        // A server that isn't connected isn't in the mode of the regular Power BI Desktop.
        new Server().Databases.Add(database);
        database.ReadWriteMode = ReadWriteMode.ReadOnly;

        var otherModel = new Model(daxModel, database);

        Assert.True(otherModel.IsReadOnly);
        Assert.True(otherModel.IsForReportServer);
    }

    [Fact]
    public void Source_HasOnlyNamesAndCompatibilityLevelForVpaxFile()
    {
        var daxModel = new Dax.Metadata.Model
        {
            CompatibilityLevel = 1600,
            ModelName = new Dax.Metadata.DaxName("Contoso"),
            ServerLocation = "OnPremise",
            ServerMode = "SharePoint",
            ServerName = new Dax.Metadata.DaxName("localhost:50000"),
            ServerVersion = "17.0.0.1",
        };

        var source = new Model(daxModel).Source;

        var expected = new ModelSource(1600, ServerName: "localhost:50000", DatabaseName: "Contoso");
        Assert.Equal(expected, source);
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

        Assert.Throws<InvalidDataException>(() => new Model(daxModel));
    }

    [Fact]
    public void Constructor_ThrowsForColumnWithoutName()
    {
        var daxModel = new Dax.Metadata.Model();
        AddColumn(AddTable(daxModel, "Sales"), "Amount").ColumnName = null;

        Assert.Throws<InvalidDataException>(() => new Model(daxModel));
    }

    private static Dax.Metadata.Measure AddMeasure(Dax.Metadata.Table daxTable, string name, string? expression)
    {
        var daxMeasure = new Dax.Metadata.Measure
        {
            Table = daxTable,
            MeasureName = new Dax.Metadata.DaxName(name),
            MeasureExpression = Dax.Metadata.DaxExpression.GetExpression(expression),
        };
        daxTable.Measures.Add(daxMeasure);

        return daxMeasure;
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
