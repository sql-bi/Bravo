using Bravo.Platform.Windows.PowerBIDesktop;
using Xunit;

namespace Bravo.Platform.Windows.Tests.PowerBIDesktop;

public sealed class PowerBIDesktopWindowTitleTests
{
    // The separators that Power BI Desktop has used before its name, by language: a hyphen, an en dash or an em
    // dash between spaces, an en dash without spaces, a no-break space before an em dash, a minus sign.
    [Theory]
    [InlineData("Sales - Power BI Desktop")]
    [InlineData("Sales – Power BI Desktop")]
    [InlineData("Sales — Power BI Desktop")]
    [InlineData("Sales–Power BI Desktop")]
    [InlineData("Sales — Power BI Desktop")]
    [InlineData("Sales − Power BI Desktop")]
    public void GetReportName_TitleThatEndsWithTheProductName_ReturnsTheNameBeforeTheSeparator(string title)
    {
        var name = PowerBIDesktopWindowTitle.GetReportName(title);

        Assert.Equal("Sales", name);
    }

    [Theory]
    [InlineData("Sales")]
    [InlineData("Sales - 2026")]
    [InlineData("Sales - Power BI Desktop - draft")]
    [InlineData("Notes on Power BI Desktop")]
    [InlineData("Power BI Desktop")]
    public void GetReportName_TitleWithoutTheSuffix_ReturnsTheTitle(string title)
    {
        var name = PowerBIDesktopWindowTitle.GetReportName(title);

        Assert.Equal(title, name);
    }

    // Only the last separator belongs to the suffix: the others are part of the name.
    [Theory]
    [InlineData("Model - Dev - Power BI Desktop", "Model - Dev")]
    [InlineData("Sales [Read-Only] - Power BI Desktop", "Sales [Read-Only]")]
    [InlineData("  Sales - Power BI Desktop  ", "Sales")]
    public void GetReportName_NameWithSeparatorsOrSpaces_KeepsThemInTheName(string title, string expected)
    {
        var name = PowerBIDesktopWindowTitle.GetReportName(title);

        Assert.Equal(expected, name);
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("   ")]
    public void GetReportName_NoTitle_ReturnsNull(string? title)
    {
        var name = PowerBIDesktopWindowTitle.GetReportName(title);

        Assert.Null(name);
    }
}
