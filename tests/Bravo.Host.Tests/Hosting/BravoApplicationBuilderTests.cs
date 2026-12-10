using System.Globalization;
using System.Net;
using System.Net.Sockets;
using Xunit;

namespace Bravo.Host.Tests.Hosting;

public sealed class BravoApplicationBuilderTests
{
    [Fact]
    public async Task Build_WithoutPortOption_ListensOnLoopbackPortChosenBySystem()
    {
        await using var app = await HostFixture.StartHostAsync();

        var address = new Uri(app.ConnectionInfo.Address);
        Assert.Equal(IPAddress.Loopback.ToString(), address.Host);
        Assert.NotEqual(0, address.Port);
    }

    [Fact]
    public async Task Build_WithPortOption_ListensOnThatPort()
    {
        var port = GetFreePort();

        await using var app = await HostFixture.StartHostAsync("--port", port.ToString(CultureInfo.InvariantCulture));

        Assert.Equal($"http://127.0.0.1:{port}", app.ConnectionInfo.Address);
    }

    private static int GetFreePort()
    {
        using var listener = new TcpListener(IPAddress.Loopback, 0);
        listener.Start();

        return ((IPEndPoint)listener.LocalEndpoint).Port;
    }
}
