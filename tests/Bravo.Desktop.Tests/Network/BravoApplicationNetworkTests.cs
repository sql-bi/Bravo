using System;
using System.Net.Http;
using System.Threading.Tasks;
using Bravo.Core.Errors;
using Bravo.Desktop.Hosting;
using Bravo.Desktop.Tests.Hosting;
using Bravo.Platform.Windows.Tests.Network;
using Microsoft.Extensions.DependencyInjection;
using Xunit;

namespace Bravo.Desktop.Tests.Network;

/// <summary>
/// Builds the application the same way <c>Program.Main</c> does, with a custom proxy in the user settings, and
/// sends requests through the clients that its <see cref="IHttpClientFactory"/> creates. The destination has a
/// host name that only the test proxy on the loopback address answers for.
/// </summary>
public sealed class BravoApplicationNetworkTests : IDisposable
{
    private static readonly Uri s_destination = new("http://service.bravo.test/models");

    private readonly TemporaryDirectory _appData = new();

    public void Dispose()
    {
        _appData.Dispose();
    }

    [Fact]
    public async Task CreateClient_CustomProxyInTheSettings_SendsTheRequestThroughTheProxy()
    {
        await using var proxy = new TestProxy();
        await using var app = CreateBuilder(proxy).Build();
        using var client = app.Services.GetRequiredService<IHttpClientFactory>().CreateClient();

        var body = await client.GetStringAsync(s_destination, TestContext.Current.CancellationToken);

        Assert.Equal(proxy.Body, body);
        Assert.Equal(s_destination.AbsoluteUri, Assert.Single(proxy.Requests).Target);
    }

    // The client is one that a library registers for itself. It gets the application's handler too, so its
    // failures have the same error codes.
    [Fact]
    public async Task CreateClient_ProxyRequiresAuthentication_ThrowsProxyAuthenticationRequired()
    {
        const string LibraryClientName = "Bravo.Tests.Library";
        await using var proxy = new TestProxy { Challenges = ["Basic realm=\"test\""] };
        var builder = CreateBuilder(proxy);
        builder.Services.AddHttpClient(LibraryClientName);
        await using var app = builder.Build();
        using var client = app.Services.GetRequiredService<IHttpClientFactory>().CreateClient(LibraryClientName);

        var exception = await Assert.ThrowsAsync<BravoException>(
            () => client.GetAsync(s_destination, TestContext.Current.CancellationToken));

        Assert.Equal(ErrorCode.ProxyAuthenticationRequired, exception.Code);
    }

    private BravoApplicationBuilder CreateBuilder(TestProxy proxy)
    {
        ProxySettingsFile.Write(_appData, proxy.Address);

        return TestHost.CreateBuilder(_appData);
    }
}
