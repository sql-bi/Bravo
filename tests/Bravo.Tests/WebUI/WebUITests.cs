using System;
using System.Linq;
using System.Text.Json;
using System.Threading.Tasks;
using Bravo.Shell;
using Bravo.Tests.Fakes;
using Bravo.Tests.Shared;
using Bravo.Tests.Shell;
using Bravo.Tests.WebView;
using Bravo.WebView;
using Microsoft.Extensions.Options;
using Xunit;

namespace Bravo.Tests.WebUI;

public sealed class WebUITests(MainFormFixture fixture) : IClassFixture<MainFormFixture>
{
    private readonly MainFormFixture _fixture = fixture;

    [Theory]
    [InlineData("https://example.com/")]
    [InlineData("http://player.vimeo.com/video/763673584")]
    [InlineData("mailto:someone@example.com")]
    public Task ContentSecurityPolicy_BlocksFramesOfOtherSites(string address) => UIThread.RunAsync(async () =>
    {
        using var window = CreateWindow();
        var webView = await ShowPageAsync(window);

        await webView.ExecuteScriptAsync(
            $"{{ const frame = document.createElement('iframe'); frame.src = {JsonSerializer.Serialize(address)}; "
                + "document.body.append(frame); }");

        await webView.WaitUntilAsync("policyViolations.includes('frame-src')");
    });

    [Fact]
    public Task ContentSecurityPolicy_BlocksScriptInInjectedMarkup() => UIThread.RunAsync(async () =>
    {
        // An inline event handler, which runs as soon as the image fails to load unless the policy blocks it.
        const string Markup = "<img src=x onerror=\"document.title = 'injected'\">";
        using var window = CreateWindow();
        var webView = await ShowPageAsync(window);

        await webView.ExecuteScriptAsync(
            $"document.body.insertAdjacentHTML('beforeend', {JsonSerializer.Serialize(Markup)})");
        await webView.WaitUntilAsync("policyViolations.includes('script-src-attr')");

        Assert.Equal("Bravo for Power BI", await webView.EvaluateAsync("document.title"));
    });

    [Fact]
    public Task Drop_VpaxFile_ShowsAnalyzeModelWithoutPolicyViolations() => UIThread.RunAsync(async () =>
    {
        using var window = CreateWindow();
        var webView = await ShowPageAsync(window);

        await DropFileAsync(webView, SampleVpaxFile.Create(), "Sales.vpax");
        await webView.WaitUntilAsync("document.querySelector('.analyze-model .tabulator-row') !== null");

        Assert.Equal("[]", await webView.EvaluateAsync("JSON.stringify(policyViolations)"));
    });

    private static Task DropFileAsync(WebViewControl webView, byte[] file, string fileName)
    {
        var content = JsonSerializer.Serialize(Convert.ToBase64String(file));
        var name = JsonSerializer.Serialize(fileName);

        // The page opens a file dropped anywhere on its window.
        return webView.ExecuteScriptAsync($$"""
            {
                const bytes = Uint8Array.from(atob({{content}}), c => c.charCodeAt(0));
                const transfer = new DataTransfer();
                transfer.items.add(new File([bytes], {{name}}));
                window.dispatchEvent(new DragEvent('drop', { dataTransfer: transfer, cancelable: true }));
            }
            """);
    }

    private static async Task<WebViewControl> ShowPageAsync(MainForm window)
    {
        var webView = window.Controls.OfType<WebViewControl>().Single();
        var completed = await webView.NavigateAsync(window.Show);
        Assert.True(completed.IsSuccess);

        // Record the policy's violations, and reload the page so that the record also covers its startup.
        await webView.CoreWebView2.AddScriptToExecuteOnDocumentCreatedAsync(
            "window.policyViolations = []; document.addEventListener('securitypolicyviolation', "
                + "e => policyViolations.push(e.effectiveDirective));");
        completed = await webView.NavigateAsync(webView.Reload);
        Assert.True(completed.IsSuccess);
        await webView.WaitUntilAsync("document.querySelector('.welcome') !== null");

        return webView;
    }

    private MainForm CreateWindow()
    {
        var options = new MainFormOptions
        {
            PageAddress = _fixture.PageAddress,
        };
        options.CreationProperties.UserDataFolder = _fixture.CreateUserDataFolder();

        return new MainForm(Options.Create(options), new FakeDialogService());
    }
}
