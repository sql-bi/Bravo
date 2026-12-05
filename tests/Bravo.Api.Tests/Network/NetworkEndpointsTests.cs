using System.Net;
using System.Threading;
using System.Threading.Tasks;
using NSubstitute;
using Xunit;

namespace Bravo.Api.Tests.Network;

public sealed class NetworkEndpointsTests
{
    private const string PromptRoute = "/network/proxy-credentials/prompt";
    private const string CredentialsRoute = "/network/proxy-credentials";

    [Fact]
    public async Task PromptProxyCredentials_UserEntersCredentials_StoresThemAndReturnsEnteredTrue()
    {
        await using var api = await TestApi.StartAsync();
        var entered = new NetworkCredential("test-user", "test-password");
        api.ProxyCredentialPrompt.PromptForCredentialsAsync(Arg.Any<string?>(), Arg.Any<CancellationToken>()).Returns(entered);

        using var response = await api.Client.PostAsync(PromptRoute, content: null, TestContext.Current.CancellationToken);

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        JsonAssert.Equal("""{ "entered": true }""", await response.ReadJsonAsync());
        api.ProxyCredentialStore.Received(1).AddOrUpdate(entered);
    }

    [Fact]
    public async Task PromptProxyCredentials_UserCancels_ReturnsEnteredFalseAndStoresNothing()
    {
        await using var api = await TestApi.StartAsync();
        api.ProxyCredentialPrompt.PromptForCredentialsAsync(Arg.Any<string?>(), Arg.Any<CancellationToken>()).Returns((NetworkCredential?)null);

        using var response = await api.Client.PostAsync(PromptRoute, content: null, TestContext.Current.CancellationToken);

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        JsonAssert.Equal("""{ "entered": false }""", await response.ReadJsonAsync());
        api.ProxyCredentialStore.DidNotReceiveWithAnyArgs().AddOrUpdate(default!);
    }

    [Fact]
    public async Task DeleteProxyCredentials_Always_RemovesTheCredentialsAndReturns204()
    {
        await using var api = await TestApi.StartAsync();

        using var response = await api.Client.DeleteAsync(CredentialsRoute, TestContext.Current.CancellationToken);

        Assert.Equal(HttpStatusCode.NoContent, response.StatusCode);
        api.ProxyCredentialStore.Received(1).Remove();
    }
}
