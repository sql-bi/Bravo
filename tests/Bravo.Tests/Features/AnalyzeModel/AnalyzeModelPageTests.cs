using System;
using System.Text.Json;
using System.Threading.Tasks;
using Bravo.Tests.Shared;
using Bravo.Tests.Shell;
using Bravo.Tests.WebView;
using Bravo.WebView;
using Xunit;

namespace Bravo.Tests.Features.AnalyzeModel;

public sealed class AnalyzeModelPageTests(MainFormFixture fixture) : IClassFixture<MainFormFixture>
{
    private readonly MainFormFixture _fixture = fixture;

    [Fact]
    public Task Drop_ShowsModelInFileWithoutPolicyViolations() => UIThread.RunAsync(async () =>
    {
        using var window = _fixture.CreateWindow();
        var webView = await window.ShowPageAsync();
        await webView.RecordPolicyViolationsAsync();
        await webView.WaitUntilAsync("document.querySelector('.welcome') !== null");

        await DropFileAsync(webView, SampleVpaxFile.Create(), "Sales.vpax");
        await webView.WaitForModelAsync();

        Assert.Equal("[]", await webView.EvaluateAsync("JSON.stringify(policyViolations)"));
    });

    [Fact]
    public Task Drop_HidesSaveButton() => UIThread.RunAsync(async () =>
    {
        using var window = _fixture.CreateWindow();
        var webView = await window.ShowHomePageAsync();

        await DropFileAsync(webView, SampleVpaxFile.Create(), "Sales.vpax");
        await webView.WaitForModelAsync();

        Assert.True(await webView.HasStateAsync(".save-vpax", "hidden"));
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
}
