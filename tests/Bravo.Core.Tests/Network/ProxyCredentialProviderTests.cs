using System.Net;
using System.Threading;
using System.Threading.Tasks;
using Bravo.Core.Network;
using NSubstitute;
using Xunit;

namespace Bravo.Core.Tests.Network;

public sealed class ProxyCredentialProviderTests
{
    private readonly IProxyCredentialPrompt _prompt = Substitute.For<IProxyCredentialPrompt>();
    private readonly IProxyCredentialStore _store = Substitute.For<IProxyCredentialStore>();
    private readonly ProxyCredentialProvider _provider;

    public ProxyCredentialProviderTests()
    {
        _provider = new ProxyCredentialProvider(_prompt, _store);
    }

    [Fact]
    public async Task GetAsync_UserEntersCredentials_StoresAndReturnsThem()
    {
        var entered = new NetworkCredential("test-user", "test-password");
        _prompt.PromptForCredentialsAsync(Arg.Any<string?>(), Arg.Any<CancellationToken>()).Returns(entered);

        var credential = await _provider.GetAsync(TestContext.Current.CancellationToken);

        Assert.Same(entered, credential);
        _store.Received(1).AddOrUpdate(entered);
    }

    [Fact]
    public async Task GetAsync_UserCancels_ReturnsNullAndLeavesTheStoredCredentialsUnchanged()
    {
        _store.GetCredential().Returns(new NetworkCredential("test-user", "test-password"));
        _prompt.PromptForCredentialsAsync(Arg.Any<string?>(), Arg.Any<CancellationToken>()).Returns((NetworkCredential?)null);

        var credential = await _provider.GetAsync(TestContext.Current.CancellationToken);

        Assert.Null(credential);
        _store.DidNotReceiveWithAnyArgs().AddOrUpdate(default!);
        _store.DidNotReceive().Remove();
    }

    [Fact]
    public async Task GetAsync_StoredCredentialsWithADomain_PromptsWithTheDomainAndUserName()
    {
        _store.GetCredential().Returns(new NetworkCredential("test-user", "test-password", "CONTOSO"));

        await _provider.GetAsync(TestContext.Current.CancellationToken);

        await _prompt.Received(1).PromptForCredentialsAsync(@"CONTOSO\test-user", TestContext.Current.CancellationToken);
    }

    [Fact]
    public async Task GetAsync_NoStoredCredentials_PromptsWithoutAUserName()
    {
        _store.GetCredential().Returns((NetworkCredential?)null);

        await _provider.GetAsync(TestContext.Current.CancellationToken);

        await _prompt.Received(1).PromptForCredentialsAsync(null, TestContext.Current.CancellationToken);
    }
}
