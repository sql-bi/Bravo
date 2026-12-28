using Bravo.Platform.Windows.PowerBI.Desktop;
using Microsoft.AnalysisServices.Tabular;
using Xunit;

namespace Bravo.Platform.Windows.Tests.PowerBI.Desktop;

public sealed class DesktopTableReaderTests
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
        var reader = new DesktopTableReader(database);

        table.Name = "Orders";
        var result = reader.ReadTable("Sales", maxRowCount: null, _ => 0);

        Assert.Equal("power-bi/desktop/data-changed", result.Error?.Code);
        Assert.Equal("Table: Sales", result.Error?.Detail);
    }
}
