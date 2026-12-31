using System;
using Bravo.Platform.Windows.PowerBI.Desktop;
using Xunit;

namespace Bravo.Platform.Windows.Tests.PowerBI.Desktop;

public sealed class DesktopExternalToolTests
{
    [Theory]
    [InlineData("PBIDesktop", "Sales", "Sales")]
    [InlineData("PBIDesktop", "Sales - Power BI Desktop", "Sales")]
    [InlineData("PBIDesktop", "Sales [Read-Only] - Power BI Desktop", "Sales")]
    [InlineData("PBIDesktop", "", null)]
    [InlineData("powershell", "Windows PowerShell", null)]
    public void GetReportName_ReadsTitleOfPowerBIDesktop(string parentName, string title, string? reportName)
    {
        Assert.Equal(reportName, DesktopExternalTool.GetReportName(parentName, title));
    }

    [Fact]
    public void GetReportName_ReturnsNullForOtherProcess()
    {
        Assert.Null(DesktopExternalTool.GetReportName(Environment.ProcessId));
        // The process ID of a script that has already exited, and what Windows returns if the process is unknown.
        Assert.Null(DesktopExternalTool.GetReportName(int.MaxValue));
        Assert.Null(DesktopExternalTool.GetReportName(0));
    }
}
