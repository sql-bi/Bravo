using System;
using System.Net;
using System.Net.Sockets;
using System.Threading.Tasks;
using Bravo.Core.PowerBI.Desktop;
using Bravo.Platform.Windows.PowerBI.Desktop;
using Microsoft.AnalysisServices;
using Xunit;

namespace Bravo.Platform.Windows.Tests.PowerBI.Desktop;

// No test connects to an Analysis Services engine: the ports of these tests are loopback ports that the test
// itself opened, or closed.
public sealed class DesktopEngineProbeTests
{
    [Fact]
    public void Classify_EngineOfPowerBIWithOneDatabase_IsSupportedWithTheNameOfTheDatabase()
    {
        var state = DesktopEngineProbe.Classify(CompatibilityMode.PowerBI, ["8f3c1d2e"]);

        Assert.Equal(new DesktopEngineState(DesktopReportConnectionMode.Supported, "8f3c1d2e"), state);
    }

    [Theory]
    [InlineData(CompatibilityMode.AnalysisServices)]
    [InlineData(CompatibilityMode.Excel)]
    [InlineData(CompatibilityMode.Unknown)]
    public void Classify_EngineInAnotherCompatibilityMode_IsNotSupportedWhateverItHolds(CompatibilityMode compatibilityMode)
    {
        var state = DesktopEngineProbe.Classify(compatibilityMode, ["8f3c1d2e"]);

        Assert.Equal(new DesktopEngineState(DesktopReportConnectionMode.UnsupportedAnalysisServicesCompatibilityMode, null), state);
    }

    [Fact]
    public void Classify_EngineWithoutADatabase_SaysThatItHoldsNone()
    {
        var state = DesktopEngineProbe.Classify(CompatibilityMode.PowerBI, []);

        Assert.Equal(new DesktopEngineState(DesktopReportConnectionMode.UnsupportedDatabaseCollectionEmpty, null), state);
    }

    [Fact]
    public void Classify_EngineWithTwoDatabases_ChoosesNone()
    {
        var state = DesktopEngineProbe.Classify(CompatibilityMode.PowerBI, ["8f3c1d2e", "0a1b2c3d"]);

        Assert.Equal(new DesktopEngineState(DesktopReportConnectionMode.UnsupportedDatabaseCollectionUnexpectedCount, null), state);
    }

    // The engine of an instance can end between the list of the TCP listeners and the connection.
    [Fact]
    public void Probe_PortThatNothingListensOn_ThrowsTheConnectionExceptionOfTheLibrary()
    {
        using var listener = new TcpListener(IPAddress.Loopback, 0);
        listener.Start();
        var port = ((IPEndPoint)listener.LocalEndpoint).Port;
        listener.Stop();

        Assert.Throws<ConnectionException>(() => DesktopEngineProbe.Probe(port));
    }

    // Without a connect time-out the library would wait without limit, and so would the list of the reports.
    [Fact]
    public async Task Probe_ListenerThatAcceptsAndNeverAnswers_GivesUp()
    {
        using var silent = new TcpListener(IPAddress.Loopback, 0);
        silent.Start();
        var port = ((IPEndPoint)silent.LocalEndpoint).Port;

        var probing = Task.Run(() => DesktopEngineProbe.Probe(port), TestContext.Current.CancellationToken);

        await Assert.ThrowsAsync<ConnectionException>(() => probing.WaitAsync(TimeSpan.FromSeconds(30), TestContext.Current.CancellationToken));
    }
}
