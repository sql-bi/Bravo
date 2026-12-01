using Bravo.Core.Reports;
using Bravo.Platform.Windows.PowerBIDesktop;
using Bravo.Platform.Windows.Reports;
using Xunit;

namespace Bravo.Platform.Windows.Tests.Reports;

public sealed class PowerBIDesktopReportSourceTests
{
    [Fact]
    public void FromInstance_InstanceWithANameAnEngineAndAPort_IsSupportedAtLocalhostAndThePort()
    {
        var instance = new PowerBIDesktopInstance { ProcessId = 9188, ReportName = "Sales", EngineProcessId = 35600, Port = 51000 };

        var report = PowerBIDesktopReportSource.FromInstance(instance);

        var expected = new LocalReport
        {
            ProcessId = 9188,
            Name = "Sales",
            ServerName = "localhost:51000",
            ConnectionMode = LocalReportConnectionMode.Supported,
        };
        Assert.Equal(expected, report);
    }

    // While Power BI Desktop starts it has an engine before it has a window with a title.
    [Fact]
    public void FromInstance_InstanceWithoutAName_IsNotReadyWhateverElseItHas()
    {
        var instance = new PowerBIDesktopInstance { ProcessId = 9188, EngineProcessId = 35600, Port = 51000 };

        var report = PowerBIDesktopReportSource.FromInstance(instance);

        var expected = new LocalReport { ProcessId = 9188, ConnectionMode = LocalReportConnectionMode.UnsupportedProcessNotReady };
        Assert.Equal(expected, report);
    }

    [Fact]
    public void FromInstance_InstanceWithoutAnEngine_SaysThatTheEngineWasNotFound()
    {
        var instance = new PowerBIDesktopInstance { ProcessId = 9188, ReportName = "Live" };

        var report = PowerBIDesktopReportSource.FromInstance(instance);

        Assert.Equal(LocalReportConnectionMode.UnsupportedAnalysisServicesProcessNotFound, report.ConnectionMode);
        Assert.Null(report.ServerName);
    }

    [Fact]
    public void FromInstance_InstanceWhoseEngineHasNoPort_SaysThatTheConnectionWasNotFound()
    {
        var instance = new PowerBIDesktopInstance { ProcessId = 9188, ReportName = "Sales", EngineProcessId = 35600 };

        var report = PowerBIDesktopReportSource.FromInstance(instance);

        Assert.Equal(LocalReportConnectionMode.UnsupportedAnalysisServicesConnectionNotFound, report.ConnectionMode);
        Assert.Null(report.ServerName);
    }
}
