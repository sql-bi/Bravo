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

    // The edition for Power BI Report Server shows its release in parentheses after the product name.
    [Theory]
    [InlineData("Sales - Power BI Desktop (September 2025)", "Sales")]
    [InlineData("Sales – Power BI Desktop (septembre 2025)", "Sales")]
    [InlineData("Sales - Power BI Desktop（2025年9月）", "Sales")]
    [InlineData("Model - Dev - Power BI Desktop (January 2026)", "Model - Dev")]
    public void GetReportName_TitleOfTheEditionForReportServer_ReturnsTheNameBeforeTheSeparator(string title, string expected)
    {
        var name = PowerBIDesktopWindowTitle.GetReportName(title);

        Assert.Equal(expected, name);
    }

    [Theory]
    [InlineData("Sales")]
    [InlineData("Sales - 2026")]
    [InlineData("Sales - Power BI Desktop - draft")]
    [InlineData("Sales - Power BI Desktop 2025")]
    [InlineData("Sales - Power BI Desktop (draft) notes")]
    [InlineData("Notes on Power BI Desktop")]
    [InlineData("Power BI Desktop")]
    [InlineData("Power BI Desktop (September 2025)")]
    public void GetReportName_TitleWithoutTheSuffix_ReturnsTheTitle(string title)
    {
        var name = PowerBIDesktopWindowTitle.GetReportName(title);

        Assert.Equal(title, name);
    }

    // Only the last separator and the last product name belong to the suffix: the others are part of the name.
    [Theory]
    [InlineData("Model - Dev - Power BI Desktop", "Model - Dev")]
    [InlineData("Sales - Power BI Desktop (copy) - Power BI Desktop", "Sales - Power BI Desktop (copy)")]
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
