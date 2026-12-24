using System.IO;
using System.Threading.Tasks;
using Bravo.Core;
using Bravo.Core.PowerBI.Desktop;
using Bravo.Core.Startup;
using Bravo.Tests.PowerBI.Desktop;
using Bravo.Tests.Shared;
using Bravo.Tests.Shell;
using Bravo.Tests.WebView;
using Bravo.WebView;
using Xunit;

namespace Bravo.Tests.Startup;

public sealed class StartupReportTests
{
    private readonly FakeDesktopEngineClient _engineClient = new();
    private readonly FakeDesktopInstanceDiscovery _instanceDiscovery = new(new DesktopInstance(1000, 50000, "Sales"));

    [Fact]
    public Task Show_OpensStartupReport() => UIThread.RunAsync(async () =>
    {
        await using var fixture = await StartAsync("localhost:50000");
        using var window = fixture.CreateWindow();

        var webView = await window.ShowHomePageAsync();

        await WaitForModelAsync(webView);
        Assert.Equal("Sales", await webView.ReadTextAsync(".chrome-tab"));
    });

    [Fact]
    public Task Show_OffersRetryWhileStartupReportLoads() => UIThread.RunAsync(async () =>
    {
        _instanceDiscovery.Instances = [new DesktopInstance(1000, 50000, "Untitled - Power BI Desktop")];
        _engineClient.HasModel = false;
        _engineClient.DaxModel = DesktopReportErrors.NotReady;
        await using var fixture = await StartAsync("localhost:50000");
        using var window = fixture.CreateWindow();

        var webView = await window.ShowHomePageAsync();
        var text = await webView.ReadTextAsync(".error-scene");
        _engineClient.DaxModel = SampleDaxModel.Create();
        await webView.ClickAsync(".error-scene .retry-call");

        await WaitForModelAsync(webView);
        Assert.Contains("is not yet ready", text);
    });

    [Theory]
    [InlineData("localhost:50001", "The report was closed in Power BI Desktop.")]
    [InlineData("<b>SERVER</b>", "This report uses a live connection")]
    public Task Show_ExplainsWhyStartupReportCannotOpen(string server, string message) => UIThread.RunAsync(async () =>
    {
        await using var fixture = await StartAsync(server);
        using var window = fixture.CreateWindow();

        var webView = await window.ShowHomePageAsync();
        var text = await webView.ReadTextAsync("#dialog-error");
        var tab = await webView.ExecuteScriptAsync("document.querySelector('.chrome-tab')");
        await webView.ClickAsync("#dialog-error .button");
        await webView.OpenReportAsync("Sales");

        await WaitForModelAsync(webView);
        Assert.Contains(message, text);
        Assert.DoesNotContain("SERVER", text);
        Assert.Equal("null", tab);
    });

    [Fact]
    public Task Show_OpensStartupReportDespiteInvalidArgument() => UIThread.RunAsync(async () =>
    {
        // The message quotes the invalid argument, which can contain markup.
        var error = StartupErrors.InvalidArguments(["Unrecognized command or argument '<b>other</b>'."]);
        await using var fixture = await StartAsync("localhost:50000", error);
        using var window = fixture.CreateWindow();

        var webView = await window.ShowHomePageAsync();

        await WaitForModelAsync(webView);
        var text = await webView.ReadTextAsync("#dialog-error");
        Assert.Contains("Bravo was started with invalid arguments.", text);
        Assert.Contains("Unrecognized command or argument '<b>other</b>'.", text);
    });

    [Fact]
    public Task Show_ReportsSettingsErrorFirst() => UIThread.RunAsync(async () =>
    {
        await using var fixture = await StartAsync("localhost:50001");
        File.WriteAllText(fixture.SettingsPath, "This isn't JSON.");
        using var window = fixture.CreateWindow();

        var webView = await window.ShowHomePageAsync();
        var text = await webView.ReadTextAsync("#dialog-error");
        var dialogCount = await webView.ExecuteScriptAsync("document.querySelectorAll('#dialog-error').length");
        await webView.ClickAsync("#dialog-error .button");

        await webView.WaitUntilAsync(
            "[...document.querySelectorAll('#dialog-error')].some(dialog => dialog.innerText.includes('was closed'))");
        Assert.Contains("usersettings.backup.json", text);
        Assert.Equal("1", dialogCount);
    });

    [Fact]
    public Task Reload_OpensStartupReportAgain() => UIThread.RunAsync(async () =>
    {
        await using var fixture = await StartAsync("localhost:50000");
        using var window = fixture.CreateWindow();
        var webView = await window.ShowHomePageAsync();
        await WaitForModelAsync(webView);

        await webView.NavigateAsync(webView.Reload);

        await WaitForModelAsync(webView);
    });

    private Task<MainFormFixture> StartAsync(string server, Error? error = null)
    {
        return MainFormFixture.StartAsync(
            instanceDiscovery: _instanceDiscovery,
            engineClient: _engineClient,
            arguments: new CommandLineArguments(server, "Sales", error));
    }

    private static Task WaitForModelAsync(WebViewControl webView)
    {
        return webView.WaitUntilAsync(
            "document.querySelectorAll('.analyze-model .tabulator-table .tabulator-row').length === 2");
    }
}
