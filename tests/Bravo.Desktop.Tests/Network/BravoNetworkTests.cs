using System;
using System.Net;
using System.Threading.Tasks;
using Bravo.Api.Tests;
using Bravo.Core.Errors;
using Bravo.Platform.Windows.Tests.Network;
using Xunit;

namespace Bravo.Desktop.Tests.Network;

/// <summary>
/// Tests the executable with a system proxy, which a test cannot set for a host in its own process: .NET reads
/// it from the <c>HTTP_PROXY</c> environment variable of the process, before the Windows proxy settings. The
/// system proxy is the test proxy on the loopback address, and the update feed has a host name that only the
/// test proxy responds for.
/// </summary>
[Collection(BravoExecutable.Collection)]
public sealed class BravoNetworkTests : IDisposable
{
    private readonly TemporaryFolder _dataFolder = new();

    public void Dispose()
    {
        _dataFolder.Dispose();
    }

    [Fact]
    public async Task GetLatestRelease_ProxyOfTheSystem_ReadsTheFeedThroughIt()
    {
        await using var proxy = new TestProxy { Body = TestUpdateFeed.Document };
        using var bravo = await BravoWithApi.StartAsync(_dataFolder, proxy.Address);

        using var response = await bravo.Client.GetAsync(TestUpdateFeed.LatestReleaseRoute, TestContext.Current.CancellationToken);

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Contains(proxy.Requests, request => request.Target.StartsWith(TestUpdateFeed.Address, StringComparison.Ordinal));
    }

    // No password is ever sent with the default Windows credentials: the proxy gets no credentials, and the user is
    // asked to enter them.
    [Fact]
    public async Task GetLatestRelease_ProxyOfTheSystemThatAsksWithBasic_IsAnswered409AndGetsNoCredentials()
    {
        await using var proxy = new TestProxy { Challenges = ["Basic realm=\"test\""] };
        using var bravo = await BravoWithApi.StartAsync(_dataFolder, proxy.Address);

        using var response = await bravo.Client.GetAsync(TestUpdateFeed.LatestReleaseRoute, TestContext.Current.CancellationToken);

        Assert.Equal(nameof(ErrorCode.ProxyAuthenticationRequired), await response.ReadProblemCodeAsync());
        Assert.All(proxy.Requests, request => Assert.Null(request.AuthorizationScheme));
    }

    // The test proxy sees only the first message of the Negotiate exchange, which contains no secret.
    [Fact]
    public async Task GetLatestRelease_ProxyOfTheSystemThatAsksWithNegotiate_IsAnsweredAsTheWindowsUser()
    {
        await using var proxy = new TestProxy { Challenges = ["Negotiate", "NTLM"] };
        using var bravo = await BravoWithApi.StartAsync(_dataFolder, proxy.Address);

        using var response = await bravo.Client.GetAsync(TestUpdateFeed.LatestReleaseRoute, TestContext.Current.CancellationToken);

        Assert.Equal(nameof(ErrorCode.ProxyAuthenticationRequired), await response.ReadProblemCodeAsync());
        Assert.Contains(proxy.Requests, request => request.AuthorizationScheme == "Negotiate");
    }
}
