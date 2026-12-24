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
        // The test's own process stands in for Analysis Services. Another copy of these tests can run at the same time,
        // in a process with the same name, so only the port tells the two apart.
        using var process = Process.GetCurrentProcess();
        using var socket = new Socket(AddressFamily.InterNetwork, SocketType.Stream, ProtocolType.Tcp);
        socket.Bind(new IPEndPoint(IPAddress.Loopback, port: 0));
        var port = ((IPEndPoint)socket.LocalEndPoint!).Port;

        var instancesBefore = AnalysisServicesInstance.GetInstances(process.ProcessName);
        socket.Listen();
        var instances = AnalysisServicesInstance.GetInstances(process.ProcessName);

        Assert.DoesNotContain(instancesBefore, instance => instance.Port == port);
        var instance = Assert.Single(instances, instance => instance.Port == port);
        Assert.Equal(AnalysisServicesInstanceType.Unknown, instance.Type);
        Assert.Equal(process.Id, instance.ProcessId);
        Assert.Equal(process.SessionId, instance.SessionId);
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
