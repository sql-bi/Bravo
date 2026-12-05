using System;
using System.Net;
using Bravo.Core.Network;
using Bravo.Core.Settings;
using NSubstitute;
using Xunit;

namespace Bravo.Core.Tests.Network;

public sealed class ProxyCredentialsTests
{
    private static readonly Uri s_proxy = new("http://proxy.bravo.test:8080/");

    private readonly IUserSettingsStore _settings = Substitute.For<IUserSettingsStore>();
    private readonly IProxyCredentialStore _store = Substitute.For<IProxyCredentialStore>();

    [Theory]
    [InlineData("Negotiate")]
    [InlineData("NTLM")]
    [InlineData("negotiate")]
    public void GetCredential_DefaultCredentialsAndIntegratedScheme_ReturnsTheDefaultNetworkCredentials(string scheme)
    {
        UseDefaultCredentials(true);

        var credential = CreateCredentials().GetCredential(s_proxy, scheme);

        Assert.Same(CredentialCache.DefaultNetworkCredentials, credential);
    }

    [Theory]
    [InlineData("Basic")]
    [InlineData("Digest")]
    public void GetCredential_DefaultCredentialsAndBasicOrDigest_ReturnsNull(string scheme)
    {
        UseDefaultCredentials(true);

        var credential = CreateCredentials().GetCredential(s_proxy, scheme);

        Assert.Null(credential);
    }

    // Windows Credential Manager isn't read for a user who doesn't use stored credentials.
    [Fact]
    public void GetCredential_DefaultCredentials_DoesNotReadTheStore()
    {
        UseDefaultCredentials(true);
        var credentials = CreateCredentials();

        _ = credentials.GetCredential(s_proxy, "Basic");
        _ = credentials.GetCredential(s_proxy, "Negotiate");

        _ = _store.DidNotReceive().GetCredential();
    }

    [Theory]
    [InlineData("Basic")]
    [InlineData("Digest")]
    [InlineData("NTLM")]
    [InlineData("Negotiate")]
    public void GetCredential_StoredCredentials_ReturnsThemForEveryScheme(string scheme)
    {
        UseDefaultCredentials(false);
        var stored = new NetworkCredential("test-user", "test-password");
        _store.GetCredential().Returns(stored);

        var credential = CreateCredentials().GetCredential(s_proxy, scheme);

        Assert.Same(stored, credential);
    }

    [Fact]
    public void GetCredential_NoStoredCredentials_FallsBackToTheDefaultNetworkCredentials()
    {
        UseDefaultCredentials(false);
        _store.GetCredential().Returns((NetworkCredential?)null);
        var credentials = CreateCredentials();

        Assert.Same(CredentialCache.DefaultNetworkCredentials, credentials.GetCredential(s_proxy, "Negotiate"));
        Assert.Null(credentials.GetCredential(s_proxy, "Basic"));
    }

    // A change to the setting or to the stored credentials takes effect the next time a proxy server requests
    // authentication, without a restart.
    [Fact]
    public void GetCredential_CredentialsStoredAfterAChallenge_ReturnsThemOnTheNextChallenge()
    {
        UseDefaultCredentials(true);
        var credentials = CreateCredentials();
        var first = credentials.GetCredential(s_proxy, "Basic");

        UseDefaultCredentials(false);
        var stored = new NetworkCredential("test-user", "test-password");
        _store.GetCredential().Returns(stored);
        var second = credentials.GetCredential(s_proxy, "Basic");

        Assert.Null(first);
        Assert.Same(stored, second);
    }

    private ProxyCredentials CreateCredentials()
    {
        return new ProxyCredentials(_settings, _store);
    }

    private void UseDefaultCredentials(bool value)
    {
        var proxy = new ProxySettings { UseDefaultCredentials = value };
        _settings.Current.Returns(UserSettings.Default with { Proxy = proxy });
    }
}
