using System.Diagnostics;
using System.Net;
using System.Net.Sockets;
using Bravo.Platform.Windows.AnalysisServices;
using Xunit;

namespace Bravo.Platform.Windows.Tests.AnalysisServices;

public sealed class AnalysisServicesInstanceTests
{
    [Fact]
    public void GetInstances_ReturnsOnlyProcessesThatAcceptConnections()
    {
        // The test's own process stands in for Analysis Services.
        using var process = Process.GetCurrentProcess();
        var instancesBefore = AnalysisServicesInstance.GetInstances(process.ProcessName);
        using var listener = new TcpListener(IPAddress.Loopback, port: 0);
        listener.Start();

        var instances = AnalysisServicesInstance.GetInstances(process.ProcessName);

        Assert.Empty(instancesBefore);
        var instance = Assert.Single(instances);
        Assert.Equal(AnalysisServicesInstanceType.Unknown, instance.Type);
        Assert.Equal(process.SessionId, instance.SessionId);
        Assert.Equal(((IPEndPoint)listener.LocalEndpoint).Port, instance.Port);
    }

    [Theory]
    [InlineData("PBIDesktop", nameof(AnalysisServicesInstanceType.PowerBIDesktop))]
    [InlineData("RSHostingService", nameof(AnalysisServicesInstanceType.PowerBIReportServer))]
    [InlineData("services", nameof(AnalysisServicesInstanceType.WindowsService))]
    [InlineData("devenv", nameof(AnalysisServicesInstanceType.VisualStudio))]
    [InlineData("explorer", nameof(AnalysisServicesInstanceType.Unknown))]
    [InlineData(null, nameof(AnalysisServicesInstanceType.Unknown))]
    public void GetInstanceType_DependsOnParentProcess(string? parentProcessName, string type)
    {
        Assert.Equal(type, AnalysisServicesInstance.GetInstanceType(parentProcessName).ToString());
    }
}
