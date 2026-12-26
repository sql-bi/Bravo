using System;
using System.Diagnostics;
using System.IO;
using Bravo.Core.PowerBI.Desktop;
using Bravo.Platform.Windows.AnalysisServices;
using Bravo.Platform.Windows.PowerBI.Desktop;
using Bravo.Tests.Shared;
using Xunit;

namespace Bravo.Platform.Windows.Tests.PowerBI.Desktop;

public sealed class DesktopInstanceDiscoveryTests
{
    [Fact]
    public void GetProcessIds_ReturnsInstanceThatHasJustStarted()
    {
        // The command prompt stands in for Power BI Desktop. It has no engine, and it waits for input.
        using var folder = new TemporaryFolder();
        var path = Path.Combine(folder.Path, "PBIDesktop.exe");
        File.Copy(Path.Combine(Environment.SystemDirectory, "cmd.exe"), path);
        var startInfo = new ProcessStartInfo(path)
        {
            CreateNoWindow = true,
            RedirectStandardInput = true,
            RedirectStandardOutput = true,
        };
        using var process = Process.Start(startInfo)!;

        var processIds = new DesktopInstanceDiscovery().GetProcessIds();
        process.Kill();
        process.WaitForExit();

        Assert.Contains(process.Id, processIds);
        Assert.DoesNotContain(process.Id, new DesktopInstanceDiscovery().GetProcessIds());
    }

    [Fact]
    public void SelectInstances_ReturnsPowerBIDesktopInstancesInSession()
    {
        var instances = new AnalysisServicesInstance[]
        {
            new(AnalysisServicesInstanceType.PowerBIDesktop, 1001, 101, SessionId: 1, Port: 50001, "Sales"),
            new(AnalysisServicesInstanceType.PowerBIDesktop, 1002, 102, SessionId: 2, Port: 50002, "Budget"),
            new(AnalysisServicesInstanceType.VisualStudio, 1003, 103, SessionId: 1, Port: 50003, "Stock"),
            new(AnalysisServicesInstanceType.WindowsService, 1004, 104, SessionId: 0, Port: 2383, ""),
        };

        var desktopInstances = DesktopInstanceDiscovery.SelectInstances(instances, sessionId: 1);

        Assert.Equal([new DesktopInstance(101, 1001, 50001, "Sales")], desktopInstances);
    }
}
