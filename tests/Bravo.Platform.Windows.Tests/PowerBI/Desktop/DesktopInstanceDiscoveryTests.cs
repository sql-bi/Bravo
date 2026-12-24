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
            new(AnalysisServicesInstanceType.PowerBIDesktop, ProcessId: 1001, SessionId: 1, Port: 50001, "Sales"),
            new(AnalysisServicesInstanceType.PowerBIDesktop, ProcessId: 1002, SessionId: 2, Port: 50002, "Budget"),
            new(AnalysisServicesInstanceType.VisualStudio, ProcessId: 1003, SessionId: 1, Port: 50003, "Stock"),
            new(AnalysisServicesInstanceType.WindowsService, ProcessId: 1004, SessionId: 0, Port: 2383, ""),
        };

        var desktopInstances = DesktopInstanceDiscovery.SelectInstances(instances, sessionId: 1);

        Assert.Equal([new DesktopInstance(1001, 50001, "Sales")], desktopInstances);
    }
}
