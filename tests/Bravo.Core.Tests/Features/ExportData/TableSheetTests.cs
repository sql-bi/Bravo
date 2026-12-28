using System.Linq;
using Bravo.Core.Features.ExportData;
using Xunit;

namespace Bravo.Core.Tests.Features.ExportData;

public sealed class TableSheetTests
{
    [Theory]
    [InlineData("Sales", "Sales")]
    [InlineData("Sales.2024", "Sales.2024")]
    [InlineData("A/B", "A_B")]
    [InlineData("[]:*?/\\\t", "________")]
    [InlineData("'Sales'", "Sales")]
    [InlineData("Città d'arte", "Città d'arte")]
    [InlineData("'", "Sheet")]
    [InlineData("History", "History_")]
    [InlineData("HISTORY", "HISTORY_")]
    [InlineData("Order History", "Order History")]
    [InlineData("1234567890123456789012345678901", "1234567890123456789012345678901")]
    [InlineData("12345678901234567890123456789012", "1234567890123456789012345678901")]
    [InlineData("123456789012345678901234567890'2", "123456789012345678901234567890")]
    [InlineData("123456789012345678901234567890😀", "123456789012345678901234567890")]
    public void Create_ChangesOnlyNamesThatExcelRefuses(string tableName, string sheetName)
    {
        Assert.Equal([sheetName], GetSheetNames([tableName]));
    }

    [Fact]
    public void Create_GivesNumberToTableWhoseNameHasToChange()
    {
        Assert.Equal(["A_B (2)", "A_B (3)", "a_b"], GetSheetNames(["A/B", "A:B", "a_b"]));
    }

    [Fact]
    public void Create_KeepsNumberWithinMaximumLength()
    {
        var names = GetSheetNames(["Sales by customer and product 2023", "Sales by customer and product 2024"]);

        Assert.Equal(["Sales by customer and product 2", "Sales by customer and produ (2)"], names);
        Assert.All(names, name => Assert.Equal(31, name.Length));
    }

    [Fact]
    public void Create_IgnoresTablesThatAreNotExported()
    {
        var sheets = TableSheet.Create(["A/B"], ["A_B", "A/B"], includeSummary: true);

        Assert.Equal([new TableSheet("A/B", "A_B")], sheets.Value);
    }

    [Fact]
    public void Create_ReservesNameOfSummary()
    {
        string[] tableNames = ["bravo export summary"];

        Assert.Equal(["bravo export summary (2)"], GetSheetNames(tableNames));
        Assert.Equal(["bravo export summary"], GetSheetNames(tableNames, includeSummary: false));
    }

    [Theory]
    [InlineData("A/straße", "A:STRASSE", "A_straße", "A_STRASSE (2)")]
    [InlineData("A/Æther", "A:aether", "A_Æther", "A_aether (2)")]
    [InlineData("A/œuvre", "A:oeuvre", "A_œuvre", "A_oeuvre (2)")]
    [InlineData("A/þing", "A:thing", "A_þing", "A_thing (2)")]
    [InlineData("Area m2", "Area m²", "Area m2", "Area m² (2)")] // Excel would accept these two, but not the library
    public void Create_GivesNumberToNameThatIsTheSameForExcel(
        string tableName,
        string otherTableName,
        string sheetName,
        string otherSheetName)
    {
        Assert.Equal([sheetName, otherSheetName], GetSheetNames([tableName, otherTableName]));
    }

    [Fact]
    public void Create_KeepsNamesThatDifferOnlyByAccent()
    {
        Assert.Equal(["Año", "Ano"], GetSheetNames(["Año", "Ano"]));
    }

    [Fact]
    public void Create_NamesTablesThatAreGone()
    {
        var sheets = TableSheet.Create(["Sales", "Old"], ["Sales"], includeSummary: true);

        Assert.Equal("export-data/tables-not-found", sheets.Error?.Code);
        Assert.Equal("'Old'", sheets.Error?.Detail);
    }

    private static string[] GetSheetNames(string[] tableNames, bool includeSummary = true)
    {
        var sheets = TableSheet.Create(tableNames, tableNames, includeSummary);

        return [.. sheets.Value.Select(sheet => sheet.SheetName)];
    }
}
