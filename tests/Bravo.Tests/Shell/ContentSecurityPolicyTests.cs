using System.Text.Json;
using System.Threading.Tasks;
using Bravo.Tests.WebView;
using Xunit;

namespace Bravo.Tests.Shell;

public sealed class ContentSecurityPolicyTests(MainFormFixture fixture) : IClassFixture<MainFormFixture>
{
    private readonly MainFormFixture _fixture = fixture;

    [Theory]
    [InlineData("https://example.com/")]
    [InlineData("http://player.vimeo.com/video/763673584")]
    [InlineData("mailto:someone@example.com")]
    public Task FrameSrc_BlocksFramesOfOtherSites(string address) => UIThread.RunAsync(async () =>
    {
        using var window = _fixture.CreateWindow();
        var webView = await window.ShowPageAsync();
        await webView.RecordPolicyViolationsAsync();

        await webView.ExecuteScriptAsync(
            $"{{ const frame = document.createElement('iframe'); frame.src = {JsonSerializer.Serialize(address)}; "
                + "document.body.append(frame); }");

        await webView.WaitUntilAsync("policyViolations.includes('frame-src')");
    });

    [Fact]
    public Task ScriptSrc_BlocksScriptInInjectedMarkup() => UIThread.RunAsync(async () =>
    {
        // An inline event handler, which runs as soon as the image fails to load unless the policy blocks it.
        const string Markup = "<img src=x onerror=\"document.title = 'injected'\">";
        using var window = _fixture.CreateWindow();
        var webView = await window.ShowPageAsync();
        await webView.RecordPolicyViolationsAsync();

        await webView.ExecuteScriptAsync(
            $"document.body.insertAdjacentHTML('beforeend', {JsonSerializer.Serialize(Markup)})");
        await webView.WaitUntilAsync("policyViolations.includes('script-src-attr')");

        Assert.Equal("Bravo for Power BI", await webView.EvaluateAsync("document.title"));
    });
}
