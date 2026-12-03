using System;
using System.Collections.Immutable;
using System.Net;
using Bravo.Core.Activation;
using Bravo.Core.Errors;
using Bravo.Core.PowerBI.Desktop;
using Bravo.Platform.Windows.PowerBI.Desktop;
using Bravo.Platform.Windows.PowerBIDesktop;
using Xunit;

namespace Bravo.Platform.Windows.Tests.PowerBI.Desktop;

public sealed class DesktopReportDataSourceTests
{
    private static readonly ImmutableArray<PowerBIDesktopInstance> s_instances =
    [
        new PowerBIDesktopInstance { ProcessId = 9188, ReportName = "Sales", EngineProcessId = 35600, Port = 51000 },
        new PowerBIDesktopInstance { ProcessId = 9200, ReportName = "Starting" },
    ];

    private readonly ActivatedServers _activatedServers = new();

    [Fact]
    public void Resolve_PortOfAnEngineThatRunsNow_IsLocalhostAndThePortWhateverTheCaseOfTheRequest()
    {
        var target = new DesktopReportTarget { ServerName = "LocalHost:51000", DatabaseName = "db" };

        var dataSource = DesktopReportDataSource.Resolve(target, _activatedServers, () => s_instances);

        Assert.Equal("localhost:51000", dataSource);
    }

    // The name localhost resolves to ::1 first: a connection by name to an engine that listens on 127.0.0.1 alone
    // starts after Windows refused ::1, about two seconds later, which is longer than the time-out of the probe.
    [Fact]
    public void Resolve_EngineWithAnIPv4Listener_IsItsAddressAndNotTheNameOfTheRequest()
    {
        ImmutableArray<PowerBIDesktopInstance> instances =
        [
            new PowerBIDesktopInstance { ProcessId = 9188, EngineProcessId = 35600, Port = 51000, Address = IPAddress.Loopback },
        ];
        var target = new DesktopReportTarget { ServerName = "localhost:51000", DatabaseName = "db" };

        var dataSource = DesktopReportDataSource.Resolve(target, _activatedServers, () => instances);

        Assert.Equal("127.0.0.1:51000", dataSource);
    }

    [Fact]
    public void ForEngineEndpoint_IPv4Address_IsTheAddressAndThePort()
    {
        Assert.Equal("127.0.0.1:51000", DesktopReportDataSource.ForEngineEndpoint(51000, IPAddress.Loopback));
    }

    // The name reaches ::1 at once, and the library is given no IPv6 address to parse.
    [Fact]
    public void ForEngineEndpoint_IPv6AddressOrNone_IsTheNameLocalhostAndThePort()
    {
        Assert.Equal("localhost:51000", DesktopReportDataSource.ForEngineEndpoint(51000, IPAddress.IPv6Loopback));
        Assert.Equal("localhost:51000", DesktopReportDataSource.ForEngineEndpoint(51000, address: null));
    }

    // The engine of a report that was closed no longer runs: the answer is that of a connection that fails, and
    // not a refusal. The other names have the form of a local engine and are the name of none.
    [Theory]
    [InlineData("localhost:51001")]
    [InlineData("localhost:51000;Password=x")]
    [InlineData("localhost:+51000")]
    [InlineData("localhost:051000")]
    [InlineData("localhost:0")]
    [InlineData("localhost:65536")]
    public void Resolve_LocalEngineNameThatNoInstanceHasNow_SaysThatTheConnectionFailed(string serverName)
    {
        var target = new DesktopReportTarget { ServerName = serverName, DatabaseName = "db" };

        var exception = Assert.Throws<BravoException>(() => DesktopReportDataSource.Resolve(target, _activatedServers, () => s_instances));

        Assert.Equal(ErrorCode.ModelConnectionFailed, exception.Code);
    }

    [Theory]
    [InlineData("server01")]
    [InlineData("127.0.0.1:51000")]
    public void Resolve_ServerThatIsNoLocalEngineAndThatNoActivationNamed_IsRefused(string serverName)
    {
        var target = new DesktopReportTarget { ServerName = serverName, DatabaseName = "db" };

        var exception = Assert.Throws<BravoException>(() => DesktopReportDataSource.Resolve(target, _activatedServers, () => s_instances));

        Assert.Equal(ErrorCode.ModelServerNotAllowed, exception.Code);
    }

    // For a report with a live connection Power BI Desktop names the remote server of the report.
    [Fact]
    public void Resolve_ServerAndDatabaseThatAnActivationNamed_IsTheServerOfTheRequest()
    {
        _activatedServers.Add(new ActivationRequest { ServerName = "server01\\tabular", DatabaseName = "Sales" });
        var target = new DesktopReportTarget { ServerName = "server01\\tabular", DatabaseName = "Sales" };

        var dataSource = DesktopReportDataSource.Resolve(target, _activatedServers, () => s_instances);

        Assert.Equal("server01\\tabular", dataSource);
    }

    // The list of the instances reads the processes and the TCP listeners of the computer.
    [Fact]
    public void Resolve_ServerNameThatIsNotOfALocalEngine_DoesNotReadTheInstances()
    {
        _activatedServers.Add(new ActivationRequest { ServerName = "server01", DatabaseName = "Sales" });
        var target = new DesktopReportTarget { ServerName = "server01", DatabaseName = "Sales" };

        var dataSource = DesktopReportDataSource.Resolve(
            target, _activatedServers, () => throw new InvalidOperationException("The instances were read."));

        Assert.Equal("server01", dataSource);
    }

    // Power BI Desktop named its own engine when it started the application as an external tool: the host
    // connects to it also when the list of the instances does not have that engine.
    [Fact]
    public void Resolve_LocalEngineThatAnActivationNamedAndNoInstanceHas_IsTheServerOfTheRequest()
    {
        _activatedServers.Add(new ActivationRequest { ServerName = "localhost:51001", DatabaseName = "db" });
        var target = new DesktopReportTarget { ServerName = "localhost:51001", DatabaseName = "db" };

        var dataSource = DesktopReportDataSource.Resolve(target, _activatedServers, () => s_instances);

        Assert.Equal("localhost:51001", dataSource);
    }

    [Fact]
    public void Resolve_ActivatedServerWithADatabaseThatNoActivationNamed_IsRefused()
    {
        _activatedServers.Add(new ActivationRequest { ServerName = "server01", DatabaseName = "Sales" });
        var target = new DesktopReportTarget { ServerName = "server01", DatabaseName = "Budget" };

        var exception = Assert.Throws<BravoException>(() => DesktopReportDataSource.Resolve(target, _activatedServers, () => s_instances));

        Assert.Equal(ErrorCode.ModelServerNotAllowed, exception.Code);
    }

    // A connection to these servers needs an access token of a signed-in user.
    [Theory]
    [InlineData("powerbi://api.powerbi.com/v1.0/myorg/Workspace")]
    [InlineData("pbiazure://api.powerbi.com")]
    [InlineData("ASAZURE://westeurope.asazure.windows.net/server")]
    public void Resolve_ServerOfThePowerBIServiceThatAnActivationNamed_IsRefused(string serverName)
    {
        _activatedServers.Add(new ActivationRequest { ServerName = serverName, DatabaseName = "Sales" });
        var target = new DesktopReportTarget { ServerName = serverName, DatabaseName = "Sales" };

        var exception = Assert.Throws<BravoException>(() => DesktopReportDataSource.Resolve(target, _activatedServers, () => s_instances));

        Assert.Equal(ErrorCode.ModelServerNotAllowed, exception.Code);
    }

    // The web UI shows the message of the error.
    [Fact]
    public void Resolve_RefusedServer_IsNotNamedInTheMessage()
    {
        var target = new DesktopReportTarget { ServerName = "<b>server01</b>", DatabaseName = "db" };

        var exception = Assert.Throws<BravoException>(() => DesktopReportDataSource.Resolve(target, _activatedServers, () => s_instances));

        Assert.DoesNotContain("server01", exception.Message, StringComparison.Ordinal);
    }
}
