using System.Linq;
using Bravo.Core.Features.ExportData;
using Xunit;

namespace Bravo.Core.Tests.Features.ExportData;

public sealed class TableFileTests
{
    [Theory]
    [InlineData("Sales", "Sales.csv")]
    [InlineData("Sales.2024", "Sales.2024.csv")]
    [InlineData(".hidden", ".hidden.csv")]
    [InlineData("A/B", "A_B.csv")]
    [InlineData("<>:\"/\\|?*\t", "__________.csv")]
    [InlineData("Città d'arte", "Città d'arte.csv")]
    [InlineData("NUL", "NUL_.csv")]
    [InlineData("con.2024", "con_.2024.csv")]
    [InlineData("COM1", "COM1_.csv")]
    [InlineData("LPT²", "LPT²_.csv")]
    [InlineData("Console", "Console.csv")]
    [InlineData("COM10", "COM10.csv")]
    public void Create_NamesFileAfterTable(string tableName, string fileName)
    {
        var files = TableFile.Create([tableName], [tableName]);

        Assert.Equal([new TableFile(tableName, fileName)], files.Value);
    }

    [Fact]
    public void Create_GivesNumberToTableWhoseNameHasToChange()
    {
        string[] tableNames = ["A/B", "A:B", "a_b", "A_B (2)"];

        var files = TableFile.Create(tableNames, tableNames);

        Assert.Equal(
            ["A_B (3).csv", "A_B (4).csv", "a_b.csv", "A_B (2).csv"],
            files.Value.Select(file => file.FileName));
    }

    [Fact]
    public void Create_GivesSameNameWhateverIsSelected()
    {
        var files = TableFile.Create(["A/B"], ["A_B", "A/B"]);

        Assert.Equal([new TableFile("A/B", "A_B (2).csv")], files.Value);
    }

    [Fact]
    public void Create_KeepsOrderOfSelection()
    {
        var files = TableFile.Create(["Sales", "Products"], ["Customers", "Products", "Sales"]);

        Assert.Equal(["Sales", "Products"], files.Value.Select(file => file.TableName));
    }

    [Fact]
    public void Create_NamesTablesThatAreGone()
    {
        var files = TableFile.Create(["Sales", "Old", "Older"], ["Sales"]);

        Assert.Equal("export-data/tables-not-found", files.Error?.Code);
        Assert.Equal("'Old', 'Older'", files.Error?.Detail);
    }

    [Fact]
    public void Create_RefusesNamesThatAreTooLong()
    {
        var longestName = new string('a', 251);
        var longName = new string('b', 252);

        Assert.True(TableFile.Create([longestName], [longestName, longName]).IsSuccess);
        var files = TableFile.Create([longestName, longName], [longestName, longName]);

        Assert.Equal("export-data/file-name-too-long", files.Error?.Code);
        Assert.Equal($"'{longName}'", files.Error?.Detail);
    }
}
