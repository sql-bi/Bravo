using System;
using System.IO;
using System.Text.Json;
using System.Text.Json.Nodes;
using System.Threading.Tasks;
using Bravo.Tests.Shared;
using Bravo.Tests.Shell;
using Bravo.Tests.WebView;
using Bravo.WebView;
using Xunit;

namespace Bravo.Tests.Features.AnalyzeModel;

public sealed class DeobfuscateVpaxTests(MainFormFixture fixture) : IClassFixture<MainFormFixture>
{
    private const string Badge = ".analyze-model .obfuscated.badge";
    private const string Dialog = "#dialog-deobfuscate";
    private const string DropArea = $"document.querySelector('{Dialog} .drop-area')";
    private const string ErrorDialog = "#dialog-error";

    private readonly MainFormFixture _fixture = fixture;

    [Fact]
    public Task Drop_ShowsBadgeForObfuscatedFileWithOtherExtension() => RunAsync(async webView =>
    {
        await webView.DropFileAsync(SampleVpaxFile.CreateObfuscated().File, "Sales.vpax");
        await webView.WaitForModelAsync();

        Assert.False(await webView.HasStateAsync(Badge, "hidden"));
        Assert.Equal("Obfuscated", await webView.ReadTextAsync(Badge), ignoreCase: true);
        Assert.DoesNotContain("Sales", await ReadTableAsync(webView));
    });

    [Fact]
    public Task Drop_ShowsNoBadgeForPlainFileWithOtherExtension() => RunAsync(async webView =>
    {
        await webView.DropFileAsync(SampleVpaxFile.Create(), "Sales.ovpax");
        await webView.WaitForModelAsync();

        Assert.True(await webView.HasStateAsync(Badge, "hidden"));
        Assert.Contains("Sales", await ReadTableAsync(webView));
    });

    [Fact]
    public Task Dictionary_BringsRealNamesBackUntilTabIsClosed() => RunAsync(async webView =>
    {
        var (file, dictionary) = SampleVpaxFile.CreateObfuscated();
        await webView.DropFileAsync(file, "Model.ovpax");
        await webView.WaitForModelAsync();

        await DropDictionaryAsync(webView, dictionary, "Model.ovpax.dict");

        await WaitForRealNamesAsync(webView);
        Assert.True(await webView.HasStateAsync(Badge, "hidden"));
        Assert.False(await webView.ExistsAsync(ErrorDialog));
        Assert.Equal("Model.ovpax", await webView.ReadTextAsync(".chrome-tab-title"));

        await webView.ClickAsync("#item-ManageDates");
        await webView.ClickAsync("#item-AnalyzeModel");
        await WaitForRealNamesAsync(webView);
        Assert.True(await webView.HasStateAsync(Badge, "hidden"));

        await webView.CloseTabAsync();
        await webView.DropFileAsync(file, "Model.ovpax");
        await webView.WaitForModelAsync();
        Assert.False(await webView.HasStateAsync(Badge, "hidden"));
        Assert.DoesNotContain("Sales", await ReadTableAsync(webView));
    });

    [Fact]
    public Task Dictionary_BringsRealNamesBackInItsTab() => RunAsync(async webView =>
    {
        const string OpenTable = "document.querySelector('.sheet:not([hidden]) .analyze-model .tabulator-table')";
        var (file, dictionary) = SampleVpaxFile.CreateObfuscated();
        await webView.DropFileAsync(file, "Model.ovpax");
        await webView.WaitForModelAsync();
        await DropDictionaryAsync(webView, dictionary, "Model.ovpax.dict");
        await WaitForRealNamesAsync(webView);

        await webView.DropFileAsync(SampleVpaxFile.CreateObfuscated().File, "Other.ovpax");
        await webView.WaitUntilAsync($"{OpenTable}?.innerText.includes('Sales') === false");
        // The tabs react to the pointer, not to a click.
        await webView.ExecuteScriptAsync(
            "document.querySelector('.chrome-tab .chrome-tab-drag-handle')"
                + ".dispatchEvent(new PointerEvent('pointerdown', { bubbles: true, button: 0 }))");

        await webView.WaitUntilAsync($"{OpenTable}?.innerText.includes('Sales') === true");
    });

    [Theory]
    [InlineData("DaxFormatter")]
    [InlineData("ExportData")]
    [InlineData("ManageDates")]
    public Task OtherPage_OffersNoSync(string page) => RunAsync(async webView =>
    {
        await webView.DropFileAsync(SampleVpaxFile.CreateObfuscated().File, "Model.ovpax");
        await webView.WaitForModelAsync();

        await webView.ClickAsync($"#item-{page}");
        await webView.WaitUntilAsync("document.querySelector('.unsupported-scene') !== null");

        // Reading the file again would bring the obfuscated names back.
        Assert.True(await webView.HasStateAsync(".unsupported-scene .ctrl-sync", "hidden"));
    });

    [Fact]
    public Task Dictionary_LeavesPageUnchangedWhenItIsWrong() => RunAsync(async webView =>
    {
        var (file, dictionary) = SampleVpaxFile.CreateObfuscated();
        await webView.DropFileAsync(file, "Model.ovpax");
        await webView.WaitForModelAsync();
        var table = await ReadTableAsync(webView);

        await DropDictionaryAsync(webView, SampleVpaxFile.CreateObfuscated().Dictionary, "Other.dict");

        var text = await webView.ReadTextAsync(ErrorDialog);
        Assert.Contains("An error occurred while deobfuscating the VPAX file.", text);
        Assert.Contains("The model has not been obfuscated with the specified dictionary.", text);
        await webView.WaitUntilAsync($"document.querySelector('{Dialog}') === null");
        Assert.False(await webView.ExistsAsync(".error-scene"));
        Assert.False(await webView.HasStateAsync(Badge, "hidden"));
        Assert.Equal(table, await ReadTableAsync(webView));

        await webView.ClickAsync($"{ErrorDialog} .button");
        await webView.WaitUntilAsync($"document.querySelector('{ErrorDialog}') === null");
        await DropDictionaryAsync(webView, dictionary, "Model.ovpax.dict");
        await WaitForRealNamesAsync(webView);
    });

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public Task Dictionary_LeavesPageUnchangedWhenVpaxFileHasChanged(bool delete) => RunAsync(async webView =>
    {
        using var folder = new TemporaryFolder();
        var path = Path.Combine(folder.Path, "Model.ovpax");
        var (file, dictionary) = SampleVpaxFile.CreateObfuscated();
        File.WriteAllBytes(path, file);
        await webView.ClickAsync(".quick-open-vpax");
        await BrowseAsync(webView, "#dialog-connect .file-browser", path);
        await webView.WaitForModelAsync();

        if (delete)
        {
            File.Delete(path);
        }
        else
        {
            File.WriteAllBytes(path, [.. file, 0]);
        }

        await DropDictionaryAsync(webView, dictionary, "Model.ovpax.dict");

        var text = await webView.ReadTextAsync(ErrorDialog);
        Assert.Contains("The file cannot be read. It may have been moved, deleted, or modified", text);
        // The user has just chosen the dictionary, so the message must say which file it means.
        Assert.Contains("Model.ovpax", text);
        Assert.False(await webView.ExistsAsync(".error-scene"));
        Assert.False(await webView.HasStateAsync(Badge, "hidden"));
    });

    [Fact]
    public Task Dictionary_LeavesPageUnchangedWhenItIsTooLarge() => RunAsync(async webView =>
    {
        await webView.DropFileAsync(SampleVpaxFile.CreateObfuscated().File, "Model.ovpax");
        await webView.WaitForModelAsync();
        await OpenDialogAsync(webView);

        await webView.DropFileAsync("new Uint8Array(100 * 1024 * 1024 + 1)", "Model.dict", DropArea);

        Assert.Contains("Bravo can open files of up to 100 MB.", await webView.ReadTextAsync(ErrorDialog));
        Assert.False(await webView.HasStateAsync(Badge, "hidden"));
    });

    [Fact]
    public Task Dialog_BrowsesForDictionary() => RunAsync(async webView =>
    {
        using var folder = new TemporaryFolder();
        var path = Path.Combine(folder.Path, "Model.ovpax.dict");
        var (file, dictionary) = SampleVpaxFile.CreateObfuscated();
        File.WriteAllBytes(path, dictionary);
        await webView.DropFileAsync(file, "Model.ovpax");
        await webView.WaitForModelAsync();
        await OpenDialogAsync(webView);

        await BrowseAsync(webView, $"{Dialog} .dict-file-browser", path);

        await WaitForRealNamesAsync(webView);
    });

    [Fact]
    public Task Dialog_RefusesFileOfOtherType() => RunAsync(async webView =>
    {
        var (file, dictionary) = SampleVpaxFile.CreateObfuscated();
        await webView.DropFileAsync(file, "Model.ovpax");
        await webView.WaitForModelAsync();

        await DropDictionaryAsync(webView, dictionary, "Model.json");
        Assert.True(await webView.ExistsAsync($"{Dialog} .drop-area.reject"));

        await webView.DropFileAsync(dictionary, "Model.DICT", DropArea);
        await WaitForRealNamesAsync(webView);
    });

    private static async Task DropDictionaryAsync(WebViewControl webView, byte[] dictionary, string fileName)
    {
        await OpenDialogAsync(webView);
        await webView.DropFileAsync(dictionary, fileName, DropArea);
    }

    private static async Task OpenDialogAsync(WebViewControl webView)
    {
        await webView.ClickAsync(Badge);
        await webView.WaitUntilAsync($"{DropArea} !== null");
    }

    /// <summary>
    /// Chooses a file from disk, as the page's "Browse" buttons do.
    /// </summary>
    private static async Task BrowseAsync(WebViewControl webView, string inputSelector, string path)
    {
        var expression = $"document.querySelector('{inputSelector}')";
        await webView.WaitUntilAsync($"{expression} !== null");

        // Only the DevTools protocol can choose a file without a native dialog.
        var input = JsonNode.Parse(await webView.CoreWebView2.CallDevToolsProtocolMethodAsync(
            "Runtime.evaluate",
            JsonSerializer.Serialize(new { expression })));
        var objectId = (string?)input!["result"]!["objectId"];
        await webView.CoreWebView2.CallDevToolsProtocolMethodAsync(
            "DOM.setFileInputFiles",
            JsonSerializer.Serialize(new { files = new[] { path }, objectId }));
    }

    private static Task<string?> ReadTableAsync(WebViewControl webView)
    {
        return webView.ReadTextAsync(".analyze-model .tabulator-table");
    }

    private static Task WaitForRealNamesAsync(WebViewControl webView)
    {
        return webView.WaitUntilAsync(
            "document.querySelector('.analyze-model .tabulator-table').innerText.includes('Sales')");
    }

    private Task RunAsync(Func<WebViewControl, Task> test) => UIThread.RunAsync(async () =>
    {
        using var window = _fixture.CreateWindow();

        await test(await window.ShowHomePageAsync());
    });
}
