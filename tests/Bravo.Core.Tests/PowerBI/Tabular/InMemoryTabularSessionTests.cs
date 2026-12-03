using System;
using Xunit;

namespace Bravo.Core.Tests.PowerBI.Tabular;

// These tests run on every operating system of continuous integration: Bravo.Core references the Analysis
// Services client library, and they fail where the library cannot build a model in memory.
public sealed class InMemoryTabularSessionTests
{
    private const string Sales = """
        {
          "name": "Sales",
          "compatibilityLevel": 1600,
          "model": {
            "tables": [
              {
                "name": "Orders",
                "columns": [
                  { "name": "Amount", "dataType": "decimal", "sourceColumn": "Amount" }
                ],
                "measures": [
                  { "name": "Total Amount", "expression": "SUM ( Orders[Amount] )" }
                ]
              }
            ]
          }
        }
        """;

    [Fact]
    public void FromJson_DatabaseOfAModelFile_HasItsTabularObjectModel()
    {
        using var session = InMemoryTabularSession.FromJson(Sales);

        var measure = session.Database.Model.Tables["Orders"].Measures["Total Amount"];
        Assert.Equal("Sales", session.Database.Name);
        Assert.Equal("SUM ( Orders[Amount] )", measure.Expression);
    }

    [Fact]
    public void FromJson_ChangeOfTheModel_IsReadBackAndCannotBeSaved()
    {
        using var session = InMemoryTabularSession.FromJson(Sales);
        var measures = session.Database.Model.Tables["Orders"].Measures;

        measures["Total Amount"].Expression = "SUMX ( Orders, Orders[Amount] )";

        Assert.Equal("SUMX ( Orders, Orders[Amount] )", measures["Total Amount"].Expression);
        Assert.False(session.Database.Model.HasLocalChanges);
        Assert.Throws<InvalidOperationException>(() => session.Database.Model.SaveChanges());
    }
}
