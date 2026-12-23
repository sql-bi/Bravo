using Bravo.Core.PowerBI.Desktop;
using Bravo.Platform.Windows.AnalysisServices;
using Bravo.Platform.Windows.PowerBI.Desktop;
using Xunit;

namespace Bravo.Platform.Windows.Tests.PowerBI.Desktop;

public sealed class DesktopInstanceDiscoveryTests
{
    [Fact]
    public void SelectInstances_ReturnsPowerBIDesktopInstancesInSession()
    {
        var instances = new AnalysisServicesInstance[]
        {
            new(AnalysisServicesInstanceType.PowerBIDesktop, SessionId: 1, Port: 50001, WindowTitle: "Sales"),
            new(AnalysisServicesInstanceType.PowerBIDesktop, SessionId: 2, Port: 50002, WindowTitle: "Budget"),
            new(AnalysisServicesInstanceType.VisualStudio, SessionId: 1, Port: 50003, WindowTitle: "Stock"),
            new(AnalysisServicesInstanceType.WindowsService, SessionId: 0, Port: 2383, WindowTitle: ""),
        };

        var desktopInstances = DesktopInstanceDiscovery.SelectInstances(instances, sessionId: 1);

        Assert.Equal([new DesktopInstance(50001, "Sales")], desktopInstances);
    }
}
