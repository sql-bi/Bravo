using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using System.Net;
using System.Net.Sockets;
using System.Threading.Tasks;
using Bravo.Platform.Windows.PowerBIDesktop;
using Xunit;

namespace Bravo.Platform.Windows.Tests.PowerBIDesktop;

// No test lists or reads the Power BI Desktop processes on this computer. The Windows call tests use the test
// process, a child process, TCP listeners, and windows that the test creates, and they look only at those.
public sealed class PowerBIDesktopInstanceTests
{
    private const int PowerBIDesktop = 100;
    private const int AnalysisServices = 200;

    private static readonly Dictionary<int, string> s_noTitles = [];

    [Fact]
    public void Create_AnalysisServicesInstanceThatListensOnBothLoopbackAddresses_HasItsIPv4EndPoint()
    {
        (int, IPEndPoint)[] listeners = [Listener(AnalysisServices, IPAddress.IPv6Loopback, 51000), Listener(AnalysisServices, IPAddress.Loopback, 51000)];
        var titles = new Dictionary<int, string> { [PowerBIDesktop] = "Sales - Power BI Desktop" };

        var instances = PowerBIDesktopInstance.Create([PowerBIDesktop], [(AnalysisServices, PowerBIDesktop)], listeners, titles);

        var expected = new PowerBIDesktopInstance
        {
            ProcessId = PowerBIDesktop,
            ReportName = "Sales",
            AnalysisServicesProcessId = AnalysisServices,
            AnalysisServicesEndPoint = new IPEndPoint(IPAddress.Loopback, 51000),
        };
        Assert.Equal(expected, Assert.Single(instances));
    }

    [Fact]
    public void Create_SeveralProcesses_GivesEachItsOwnAnalysisServicesInstance()
    {
        (int, int)[] analysisServices = [(201, 101), (200, 100)];
        (int, IPEndPoint)[] listeners = [Listener(200, IPAddress.Loopback, 51000), Listener(201, IPAddress.Loopback, 52000)];

        var instances = PowerBIDesktopInstance.Create([100, 101], analysisServices, listeners, s_noTitles);

        PowerBIDesktopInstance[] expected =
        [
            new() { ProcessId = 100, AnalysisServicesProcessId = 200, AnalysisServicesEndPoint = new IPEndPoint(IPAddress.Loopback, 51000) },
            new() { ProcessId = 101, AnalysisServicesProcessId = 201, AnalysisServicesEndPoint = new IPEndPoint(IPAddress.Loopback, 52000) },
        ];
        Assert.Equal(expected, instances);
    }

    // Power BI Desktop has no Analysis Services instance yet while it starts.
    [Fact]
    public void Create_NoAnalysisServicesChild_HasNoAnalysisServicesInstance()
    {
        var instances = PowerBIDesktopInstance.Create([PowerBIDesktop], [(AnalysisServices, 999)], [Listener(AnalysisServices, IPAddress.Loopback, 51000)], s_noTitles);

        Assert.Equal(new PowerBIDesktopInstance { ProcessId = PowerBIDesktop }, Assert.Single(instances));
    }

    [Fact]
    public void Create_TwoAnalysisServicesChildren_HasNoAnalysisServicesInstance()
    {
        (int, IPEndPoint)[] listeners = [Listener(200, IPAddress.Loopback, 51000), Listener(201, IPAddress.Loopback, 52000)];

        var instances = PowerBIDesktopInstance.Create([PowerBIDesktop], [(200, PowerBIDesktop), (201, PowerBIDesktop)], listeners, s_noTitles);

        Assert.Equal(new PowerBIDesktopInstance { ProcessId = PowerBIDesktop }, Assert.Single(instances));
    }

    [Fact]
    public void Create_AnalysisServicesInstanceThatDoesNotListen_HasNoEndPoint()
    {
        var instances = PowerBIDesktopInstance.Create([PowerBIDesktop], [(AnalysisServices, PowerBIDesktop)], [Listener(300, IPAddress.Loopback, 51000)], s_noTitles);

        Assert.Equal(new PowerBIDesktopInstance { ProcessId = PowerBIDesktop, AnalysisServicesProcessId = AnalysisServices }, Assert.Single(instances));
    }

    [Fact]
    public void Create_ListenersOutsideTheLoopbackAddresses_AreIgnored()
    {
        (int, IPEndPoint)[] listeners =
        [
            Listener(AnalysisServices, IPAddress.Any, 50000),
            Listener(AnalysisServices, IPAddress.Parse("192.168.1.10"), 50001),
            Listener(AnalysisServices, IPAddress.IPv6Loopback, 51000),
        ];

        var instances = PowerBIDesktopInstance.Create([PowerBIDesktop], [(AnalysisServices, PowerBIDesktop)], listeners, s_noTitles);

        Assert.Equal(new IPEndPoint(IPAddress.IPv6Loopback, 51000), Assert.Single(instances).AnalysisServicesEndPoint);
    }

    [Fact]
    public void Create_SeveralLoopbackListeners_TakesTheIPv4OneWithTheLowestPort()
    {
        (int, IPEndPoint)[] listeners =
        [
            Listener(AnalysisServices, IPAddress.IPv6Loopback, 50000),
            Listener(AnalysisServices, IPAddress.Loopback, 52000),
            Listener(AnalysisServices, IPAddress.Loopback, 51000),
        ];

        var instances = PowerBIDesktopInstance.Create([PowerBIDesktop], [(AnalysisServices, PowerBIDesktop)], listeners, s_noTitles);

        Assert.Equal(new IPEndPoint(IPAddress.Loopback, 51000), Assert.Single(instances).AnalysisServicesEndPoint);
    }

    [Fact]
    public void GetProcessIds_NameOfThisProcess_ListsThisProcessInItsOwnSessionOnly()
    {
        using var current = Process.GetCurrentProcess();

        Assert.Contains(current.Id, PowerBIDesktopInstance.GetProcessIds(current.ProcessName, current.SessionId));
        Assert.DoesNotContain(current.Id, PowerBIDesktopInstance.GetProcessIds(current.ProcessName, current.SessionId + 1));
    }

    [Fact]
    public void GetProcessesByFileName_ChildOfThisProcess_IsListedWithThisProcessAsItsParent()
    {
        // The pause command waits for a key on its standard input, which the test redirects and never writes to.
        var startInfo = new ProcessStartInfo(Environment.ExpandEnvironmentVariables(@"%SystemRoot%\System32\cmd.exe"), "/d /c pause")
        {
            UseShellExecute = false,
            CreateNoWindow = true,
            RedirectStandardInput = true,
            RedirectStandardOutput = true,
        };
        using var child = Process.Start(startInfo);
        Assert.NotNull(child);
        try
        {
            // The file name is compared without regard to case.
            var processes = PowerBIDesktopInstance.GetProcessesByFileName("CMD.EXE");

            Assert.Contains((child.Id, Environment.ProcessId), processes);
        }
        finally
        {
            child.Kill();
            child.WaitForExit();
        }
    }

    [Theory]
    [InlineData("127.0.0.1")]
    [InlineData("::1")]
    public void GetTcpListeners_LoopbackListenerOfThisProcess_IsListed(string address)
    {
        var loopback = IPAddress.Parse(address);
        Assert.SkipWhen(loopback.AddressFamily == AddressFamily.InterNetworkV6 && !Socket.OSSupportsIPv6, "IPv6 isn't available.");
        using var listener = new TcpListener(loopback, 0);
        listener.Start();

        var listeners = PowerBIDesktopInstance.GetTcpListeners();

        var endPoints = listeners.Where(row => row.ProcessId == Environment.ProcessId).Select(row => row.EndPoint);
        Assert.Contains((IPEndPoint)listener.LocalEndpoint, endPoints);
    }

    // Process.MainWindowTitle would return the empty title of the window on top.
    [Fact]
    public async Task GetMainWindowTitles_UntitledWindowAboveTheTitledOne_ReturnsTheTitle()
    {
        var title = CreateTitle();
        using var titled = await TestWindow.ShowAsync(title);
        using var untitled = await TestWindow.ShowAsync(string.Empty, topMost: true);

        var titles = PowerBIDesktopInstance.GetMainWindowTitles(new HashSet<int> { Environment.ProcessId });

        Assert.Equal(title, titles[Environment.ProcessId]);
    }

    // Process 0 is the System Idle Process, which has no windows.
    [Fact]
    public void GetMainWindowTitles_ProcessWithoutWindows_ReturnsNoTitle()
    {
        Assert.Empty(PowerBIDesktopInstance.GetMainWindowTitles(new HashSet<int> { 0 }));
    }

    // Runs the whole discovery on the test process, which has no Analysis Services child.
    [Fact]
    public async Task GetInstances_ThisProcessWithAWindow_ReturnsItWithItsReportNameAndNoAnalysisServicesInstance()
    {
        using var current = Process.GetCurrentProcess();
        var reportName = CreateTitle();
        using var window = await TestWindow.ShowAsync($"{reportName} - Power BI Desktop");

        var instances = PowerBIDesktopInstance.GetInstances(current.ProcessName);

        var expected = new PowerBIDesktopInstance { ProcessId = current.Id, ReportName = reportName };
        Assert.Equal(expected, Assert.Single(instances, instance => instance.ProcessId == current.Id));
    }

    // The window title separators that Power BI Desktop uses in its languages are a hyphen-minus, an en dash, or an
    // em dash between spaces, an en dash without spaces, and a no-break space with an em dash.
    [Theory]
    [InlineData("Sales - Power BI Desktop")]
    [InlineData("Sales \u2013 Power BI Desktop")]
    [InlineData("Sales \u2014 Power BI Desktop")]
    [InlineData("Sales\u2013Power BI Desktop")]
    [InlineData("Sales\u00A0\u2014 Power BI Desktop")]
    public void GetReportName_TitleThatEndsWithTheProductName_ReturnsTheNameBeforeTheSeparator(string title)
    {
        Assert.Equal("Sales", PowerBIDesktopInstance.GetReportName(title));
    }

    [Theory]
    [InlineData("Sales - Power BI Desktop (September 2025)", "Sales")]
    [InlineData("Sales \u2013 Power BI Desktop (septembre 2025)", "Sales")]
    [InlineData("Model - Dev - Power BI Desktop (January 2026)", "Model - Dev")]
    public void GetReportName_TitleOfTheReportServerEdition_ReturnsTheNameBeforeTheSeparator(string title, string expected)
    {
        Assert.Equal(expected, PowerBIDesktopInstance.GetReportName(title));
    }

    [Theory]
    [InlineData("Sales")]
    [InlineData("Sales - 2026")]
    [InlineData("Sales - Power BI Desktop - draft")]
    [InlineData("Sales - Power BI Desktop 2025")]
    [InlineData("Sales - Power BI Desktop (draft) notes")]
    [InlineData("Sales \u2212 Power BI Desktop")]
    [InlineData("Notes on Power BI Desktop")]
    [InlineData("Power BI Desktop")]
    [InlineData("Power BI Desktop (September 2025)")]
    public void GetReportName_TitleWithoutTheSuffix_ReturnsTheTitle(string title)
    {
        Assert.Equal(title, PowerBIDesktopInstance.GetReportName(title));
    }

    [Theory]
    [InlineData("Model - Dev - Power BI Desktop", "Model - Dev")]
    [InlineData("Sales - Power BI Desktop (copy) - Power BI Desktop", "Sales - Power BI Desktop (copy)")]
    [InlineData("Sales [Read-Only] - Power BI Desktop", "Sales [Read-Only]")]
    public void GetReportName_NameWithSeparators_KeepsThemInTheName(string title, string expected)
    {
        Assert.Equal(expected, PowerBIDesktopInstance.GetReportName(title));
    }

    [Fact]
    public void GetReportName_TitleWithLeadingOrTrailingSpaces_TrimsThem()
    {
        Assert.Equal("Sales", PowerBIDesktopInstance.GetReportName("  Sales - Power BI Desktop  "));
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("   ")]
    public void GetReportName_NoTitle_ReturnsNull(string? title)
    {
        Assert.Null(PowerBIDesktopInstance.GetReportName(title));
    }

    private static (int, IPEndPoint) Listener(int processId, IPAddress address, int port)
    {
        return (processId, new IPEndPoint(address, port));
    }

    private static string CreateTitle()
    {
        return $"Bravo.Tests.{Guid.NewGuid():N}";
    }
}
