using System.Data.Common;
using Bravo.Core.PowerBI.Desktop;
using Xunit;

namespace Bravo.Core.Tests.PowerBI.Desktop;

public sealed class DesktopInstanceTests
{
    [Theory]
    [InlineData(null, 2)]
    [InlineData("Sales; 2026", 3)]
    public void CreateConnectionString_AddsDatabaseOnlyIfGiven(string? databaseName, int valueCount)
    {
        var instance = new DesktopInstance(ProcessId: 100, EngineProcessId: 1000, EnginePort: 50000, "Sales");

        var connectionString = instance.CreateConnectionString("Bravo-1", databaseName);

        var values = new DbConnectionStringBuilder
        {
            ConnectionString = connectionString,
        };
        Assert.Equal("localhost:50000", values["Data Source"]);
        Assert.Equal("Bravo-1", values["Application Name"]);
        Assert.Equal(databaseName is not null, values.TryGetValue("Initial Catalog", out var database));
        Assert.Equal(databaseName, database);
        Assert.Equal(valueCount, values.Count);
    }

    [Theory]
    [InlineData(0, "Sales", "power-bi/desktop/live-connection")]
    [InlineData(0, "Sales [Read-Only] - Power BI Desktop", "power-bi/desktop/live-connection")]
    [InlineData(0, "", "power-bi/desktop/not-ready")]
    [InlineData(0, "Untitled - Power BI Desktop", "power-bi/desktop/not-ready")]
    [InlineData(2, "Sales", "power-bi/desktop/not-ready")]
    public void GetMissingModelError_DependsOnTitleAndDatabases(int databaseCount, string title, string code)
    {
        var instance = new DesktopInstance(ProcessId: 100, EngineProcessId: 1000, EnginePort: 50000, title);

        Assert.Equal(code, instance.GetMissingModelError(databaseCount).Code);
    }

    [Theory]
    [InlineData("Sales", "Sales.pbix", true)]
    [InlineData("Sales", "sales.PBIX", true)]
    [InlineData("Sales.2026", "Sales.2026.pbix", true)]
    [InlineData("Sales - Power BI Desktop", "Sales.pbix", true)]
    [InlineData("Sales [Read-Only] - Power BI Desktop", "Sales.pbix", true)]
    [InlineData("Sales [Q1]", "Sales [Q1].pbix", true)]
    [InlineData("Sales [Q1] - Power BI Desktop", "Sales [Q1].pbix", true)]
    [InlineData("Training - Power BI Desktop", "Training - Power BI Desktop.pbix", true)]
    [InlineData("Sales [Q1]", "Sales.pbix", false)]
    [InlineData("Sales Q1", "Sales.pbix", false)]
    [InlineData("Untitled - Power BI Desktop", "Sales.pbix", false)]
    [InlineData("", "Sales.pbix", false)]
    public void HasLoaded_ComparesTitleWithNameOfFile(string title, string path, bool hasLoaded)
    {
        var instance = new DesktopInstance(ProcessId: 100, EngineProcessId: 1000, EnginePort: 50000, title);

        Assert.Equal(hasLoaded, instance.HasLoaded(path));
    }
}
