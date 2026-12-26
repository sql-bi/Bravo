using Bravo.Core.PowerBI.Desktop;
using Xunit;

namespace Bravo.Core.Tests.PowerBI.Desktop;

public sealed class DesktopInstanceTests
{
    [Theory]
    [InlineData(0, "Sales", "power-bi/desktop/live-connection")]
    [InlineData(0, "Sales [Read-Only] - Power BI Desktop", "power-bi/desktop/live-connection")]
    [InlineData(0, "", "power-bi/desktop/not-ready")]
    [InlineData(0, "Untitled - Power BI Desktop", "power-bi/desktop/not-ready")]
    [InlineData(2, "Sales", "power-bi/desktop/not-ready")]
    public void GetMissingModelError_DependsOnTitleAndDatabases(int databaseCount, string title, string code)
    {
        var instance = new DesktopInstance(EngineProcessId: 1000, EnginePort: 50000, title);

        Assert.Equal(code, instance.GetMissingModelError(databaseCount).Code);
    }
}
