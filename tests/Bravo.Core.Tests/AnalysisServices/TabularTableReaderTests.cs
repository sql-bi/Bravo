using Bravo.Core.AnalysisServices;
using Microsoft.AnalysisServices.Tabular;
using Xunit;

namespace Bravo.Core.Tests.AnalysisServices;

public sealed class TabularTableReaderTests
{
    [Fact]
    public void ReadTable_ReturnsErrorIfTableIsGone()
    {
        var table = new Table
        {
            Name = "Sales",
            Partitions =
            {
                new Partition { Name = "Sales" },
            },
        };
        var database = new Database
        {
            Model = new Model
            {
                Tables =
                {
                    table,
                },
            },
        };
        var reader = new TabularTableReader(database, batchSize: 1000);

        table.Name = "Orders";
        var result = reader.ReadTable("Sales", maxRowCount: null, _ => 0);

        Assert.Equal("analysis-services/data-changed", result.Error?.Code);
        Assert.Equal("Table: Sales", result.Error?.Detail);
    }
}
