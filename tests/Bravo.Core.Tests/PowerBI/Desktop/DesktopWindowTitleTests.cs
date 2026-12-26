using Bravo.Core.PowerBI.Desktop;
using Xunit;

namespace Bravo.Core.Tests.PowerBI.Desktop;

public sealed class DesktopWindowTitleTests
{
    [Theory]
    [InlineData("Sales - Power BI Desktop")] // English
    [InlineData("Sales \u2013 Power BI Desktop")] // German
    [InlineData("Sales \u2014 Power BI Desktop")] // Polish
    [InlineData("Sales\u2013Power BI Desktop")] // Estonian
    [InlineData("Sales\u00A0\u2014 Power BI Desktop")] // Latvian
    [InlineData("Sales - Power BI Desktop (May 2026)")] // Report Server
    public void Parse_RemovesApplicationName(string title)
    {
        var windowTitle = DesktopWindowTitle.Parse(title);

        Assert.Equal(new DesktopWindowTitle("Sales", MayBeLoading: true), windowTitle);
    }

    [Theory]
    [InlineData("Sales")]
    [InlineData("Sales - 2026")]
    [InlineData("Power BI Desktop")]
    [InlineData("Sales - Power BI Desktop training")]
    public void Parse_KeepsTitleWithoutApplicationName(string title)
    {
        var windowTitle = DesktopWindowTitle.Parse(title);

        Assert.Equal(new DesktopWindowTitle(title, MayBeLoading: false), windowTitle);
    }

    [Theory]
    [InlineData("Sales - 2026 - Power BI Desktop", "Sales - 2026")]
    [InlineData("Sales [Read-Only] - Power BI Desktop", "Sales [Read-Only]")]
    [InlineData("Intro - Power BI Desktop - Power BI Desktop", "Intro - Power BI Desktop")]
    public void Parse_RemovesOnlyTheEnd(string title, string reportName)
    {
        var windowTitle = DesktopWindowTitle.Parse(title);

        Assert.Equal(reportName, windowTitle.ReportName);
    }

    [Theory]
    [InlineData("Sales [Read-Only] - Power BI Desktop")] // English
    [InlineData("Sales [\u53EA\u8BFB] - Power BI Desktop")] // Chinese
    [InlineData("Sales [Read-Only] - Power BI Desktop (May 2026)")] // Report Server
    public void Parse_RecognizesLoadedReadOnlyReport(string title)
    {
        var windowTitle = DesktopWindowTitle.Parse(title);

        Assert.False(windowTitle.MayBeLoading);
        Assert.Equal("Sales", windowTitle.NameWithoutMarker);
    }

    [Fact]
    public void Parse_AcceptsEmptyTitle()
    {
        var windowTitle = DesktopWindowTitle.Parse("");

        Assert.Equal(new DesktopWindowTitle("", MayBeLoading: true), windowTitle);
    }
}
