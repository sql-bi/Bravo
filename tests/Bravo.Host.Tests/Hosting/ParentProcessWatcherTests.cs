using System.Net;
using Xunit;

namespace Bravo.Host.Tests.Hosting;

public sealed class ParentProcessWatcherTests
{
    private const string AnyApiRoute = "/api/bootstrap";

    [Fact]
    public async Task Host_WithStopOnStdinClose_StopsWhenStandardInputCloses()
    {
        await using var host = await HostProcess.StartAsync("--stop-on-stdin-close", "true");
        using var response = await host.Client.GetAsync(AnyApiRoute, TestContext.Current.CancellationToken);
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);

        host.CloseStandardInput();

        Assert.Equal(0, await host.WaitForExitAsync());
    }

    [Fact]
    public async Task Host_WithoutStopOnStdinClose_KeepsRunningWhenStandardInputCloses()
    {
        await using var host = await HostProcess.StartAsync();

        host.CloseStandardInput();

        await Task.Delay(TimeSpan.FromSeconds(1), TestContext.Current.CancellationToken);
        using var response = await host.Client.GetAsync(AnyApiRoute, TestContext.Current.CancellationToken);
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
    }
}
