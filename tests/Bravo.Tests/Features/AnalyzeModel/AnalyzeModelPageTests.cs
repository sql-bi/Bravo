using System.Threading.Tasks;
using Bravo.Tests.Shared;
using Bravo.Tests.Shell;
using Bravo.Tests.WebView;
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

        await webView.DropFileAsync(SampleVpaxFile.Create(), "Sales.vpax");
        await webView.WaitForModelAsync();

        Assert.Equal("[]", await webView.EvaluateAsync("JSON.stringify(policyViolations)"));
    });

    [Fact]
    public Task Drop_HidesSaveButton() => UIThread.RunAsync(async () =>
    {
        using var window = _fixture.CreateWindow();
        var webView = await window.ShowHomePageAsync();

        await webView.DropFileAsync(SampleVpaxFile.Create(), "Sales.vpax");
        await webView.WaitForModelAsync();

        Assert.True(await webView.HasStateAsync(".save-vpax", "hidden"));
    });
}
