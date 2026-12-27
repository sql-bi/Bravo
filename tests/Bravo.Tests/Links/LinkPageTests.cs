using System;
using System.ComponentModel;
using System.Threading.Tasks;
using Bravo.Core.Links;
using Bravo.Tests.Shared;
using Bravo.Tests.Shell;
using Bravo.Tests.WebView;
using Xunit;

namespace Bravo.Tests.Links;

public sealed class LinkPageTests : IAsyncLifetime
{
    private const string DocumentationLink = ".welcome [href=\"https://docs.sqlbi.com/bravo\"]";

    private readonly FakeBrowserLauncher _browserLauncher = new();
    private MainFormFixture _fixture = null!;

    public async ValueTask InitializeAsync()
    {
        _fixture = await MainFormFixture.StartAsync(browserLauncher: _browserLauncher);
    }

    public ValueTask DisposeAsync()
    {
        return _fixture.DisposeAsync();
    }

    [Fact]
    public Task Click_OpensBrowser() => _fixture.RunOnHomePageAsync(async webView =>
    {
        await webView.ClickAsync(DocumentationLink);

        await Wait.UntilAsync(() => _browserLauncher.Addresses.Count == 1);
        Assert.Equal(new Uri("https://docs.sqlbi.com/bravo"), _browserLauncher.Addresses[0]);
        Assert.False(await webView.ExistsAsync("#dialog-error"));
    });

    [Fact]
    public Task Click_ShowsWhyLinkCannotBeOpened() => _fixture.RunOnHomePageAsync(async webView =>
    {
        const int AccessDenied = 5;
        _browserLauncher.Result = LinkErrors.OpenFailed(new Win32Exception(AccessDenied));

        await webView.ClickAsync(DocumentationLink);

        var text = await webView.ReadTextAsync("#dialog-error");
        Assert.Contains("Bravo cannot open the link in your browser.", text);
        Assert.Contains("Access is denied.", text);
    });
}
