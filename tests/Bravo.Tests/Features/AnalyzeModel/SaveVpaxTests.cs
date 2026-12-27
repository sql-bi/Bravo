using System;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using Bravo.Core.Features.AnalyzeModel;
using Bravo.Core.PowerBI.Desktop;
using Bravo.Tests.PowerBI.Desktop;
using Bravo.Tests.Shared;
using Bravo.Tests.Shell;
using Bravo.Tests.WebView;
using Bravo.WebView;
using Dax.Vpax.Obfuscator;
using Xunit;

namespace Bravo.Tests.Features.AnalyzeModel;

public sealed class SaveVpaxTests : IAsyncLifetime
{
    private const string BackButton = ".analyze-model ~ .scene .go-back";
    private const string ErrorPage = ".error-scene";
    private const string Notice = ".loader-container .job";
    private const string OldFile = "The old file";
    private const string SaveButton = ".save-vpax";

    private static readonly DesktopInstance s_budget = new(101, 1001, 50001, "Budget");
    private static readonly DesktopInstance s_sales = new(100, 1000, 50000, "Sales");

    private readonly FakeDesktopEngineClient _engineClient = new();
    private readonly FakeFilePicker _filePicker = new();
    private readonly TemporaryFolder _folder = new();
    private readonly FakeDesktopInstanceDiscovery _instanceDiscovery = new(s_sales);
    private readonly string _path;
    private MainFormFixture _fixture = null!;

    public SaveVpaxTests()
    {
        _path = Path.Combine(_folder.Path, "Sales.vpax");
    }

    public async ValueTask InitializeAsync()
    {
        _fixture = await MainFormFixture.StartAsync(
            instanceDiscovery: _instanceDiscovery,
            engineClient: _engineClient,
            filePicker: _filePicker);
    }

    public async ValueTask DisposeAsync()
    {
        await _fixture.DisposeAsync();
        _folder.Dispose();
    }

    [Fact]
    public Task Save_WritesModelAsItIsNow() => RunAsync(async webView =>
    {
        Assert.False(await webView.HasStateAsync(SaveButton, "hidden"));
        Assert.Equal("Save as VPAX", await webView.EvaluateAsync($"document.querySelector('{SaveButton}').title"));
        // The user changes the model after opening the tab.
        var content = SampleVpaxFile.CreateContent();
        content.DaxModel.Tables[0].TableName = new Dax.Metadata.DaxName("Sales 2027");
        _engineClient.VpaxContent = content;
        _engineClient.IsReadingStatistics = true;

        await webView.ClickAsync(SaveButton);
        await _filePicker.Opened.WithTimeout();
        Assert.False(await webView.ExistsAsync(Notice));
        Assert.True(await IsDisabledAsync(webView));

        _filePicker.Close(_path);
        Assert.Equal("Generating VPAX...", await webView.ReadTextAsync(Notice));
        Assert.True(await webView.ExistsAsync(BackButton));

        _engineClient.IsReadingStatistics = false;
        await WaitForPageAsync(webView);
        Assert.False(await IsDisabledAsync(webView));
        Assert.False(await webView.ExistsAsync("#dialog-error"));
        using var file = File.OpenRead(_path);
        Assert.Equal("Sales 2027", Assert.Single(VpaxFile.Read(file).Value.Tables).Name);
    });

    [Fact]
    public Task Save_WritesObfuscatedFileWithItsDictionary() => RunAsync(async webView =>
    {
        var path = Path.Combine(_folder.Path, "Sales.ovpax");
        _filePicker.Close(path);

        await webView.ClickAsync(SaveButton);

        await WaitUntilEnabledAsync(webView);
        await WaitForPageAsync(webView);
        // Nothing tells the user about the dictionary, as in Bravo 1.x.
        Assert.False(await webView.ExistsAsync(".dialog"));
        Assert.Equal([path, $"{path}.dict"], Directory.GetFileSystemEntries(_folder.Path).Order());
    });

    [Fact]
    public Task Save_ChangesNothingWhenUserCancelsDialog() => RunAsync(async webView =>
    {
        _filePicker.Close(null);

        await webView.ClickAsync(SaveButton);
        await _filePicker.Opened.WithTimeout();
        await WaitUntilEnabledAsync(webView);

        Assert.False(await webView.ExistsAsync(Notice));
        Assert.False(await webView.ExistsAsync(ErrorPage));
        Assert.False(_engineClient.VpaxExtractionStarted.IsCompleted);
    });

    [Fact]
    public Task Save_OpensOneDialogForDoubleClick() => RunAsync(async webView =>
    {
        await webView.ClickAsync(SaveButton);
        await webView.ClickAsync(SaveButton);
        await _filePicker.Opened.WithTimeout();
        await Task.Delay(TimeSpan.FromSeconds(1), TestContext.Current.CancellationToken);

        Assert.Equal(1, _filePicker.Count);
    });

    [Fact]
    public Task Save_ShowsNoDialogForClosedReport() => RunAsync(async webView =>
    {
        _instanceDiscovery.Instances = [];

        await webView.ClickAsync(SaveButton);

        Assert.Contains("The report was closed in Power BI Desktop.", await webView.ReadTextAsync(ErrorPage));
        Assert.Equal(0, _filePicker.Count);
        await webView.ClickAsync(BackButton);
        await WaitForPageAsync(webView);
        await webView.WaitForClosedReportAsync();
        Assert.True(await IsDisabledAsync(webView));
    });

    [Fact]
    public Task Save_ShowsThatReportWasClosedDuringRead() => RunAsync(async webView =>
    {
        File.WriteAllText(_path, OldFile);
        _engineClient.VpaxContent = DesktopReportErrors.ConnectionFailed(new InvalidOperationException("Lost"));
        await StartSaveAsync(webView);

        _instanceDiscovery.Instances = [];
        _engineClient.IsReadingStatistics = false;

        Assert.Contains("The report was closed in Power BI Desktop.", await webView.ReadTextAsync(ErrorPage));
        await webView.WaitForClosedReportAsync();
        Assert.True(await IsDisabledAsync(webView));
        Assert.Equal(OldFile, File.ReadAllText(_path));
    });

    [Fact]
    public Task Save_ShowsErrorOfEngine() => RunAsync(async webView =>
    {
        File.WriteAllText(_path, OldFile);
        var cause = new InvalidOperationException("Column 'Margin' has an error.");
        _engineClient.VpaxContent = DesktopReportErrors.ReadFailed(cause);
        _filePicker.Close(_path);

        await webView.ClickAsync(SaveButton);

        var text = await webView.ReadTextAsync(ErrorPage);
        Assert.Contains("Bravo couldn't read the report's model.", text);
        Assert.Contains("Column 'Margin' has an error.", text);
        Assert.Equal(OldFile, File.ReadAllText(_path));
        await webView.ClickAsync(BackButton);
        await WaitForPageAsync(webView);
        Assert.False(await IsDisabledAsync(webView));
    });

    [Fact]
    public Task Save_ShowsWhyFileCannotBeWritten() => RunAsync(async webView =>
    {
        File.WriteAllText(_path, OldFile);
        _filePicker.Close(_path);
        using (File.Open(_path, FileMode.Open, FileAccess.Read, FileShare.Read))
        {
            await webView.ClickAsync(SaveButton);

            var text = await webView.ReadTextAsync(ErrorPage);
            Assert.Contains("An error has occurred while exporting the VPAX file.", text);
            Assert.Contains("being used by another process", text);
        }

        Assert.Equal(OldFile, File.ReadAllText(_path));
    });

    [Fact]
    public Task Save_ShowsWhyObfuscationFailed() => RunAsync(async webView =>
    {
        var content = SampleVpaxFile.CreateContent();
        // The library refuses a model that is already obfuscated.
        new VpaxObfuscator().Obfuscate(content.DaxModel);
        _engineClient.VpaxContent = content;
        _filePicker.Close(Path.Combine(_folder.Path, "Sales.ovpax"));

        await webView.ClickAsync(SaveButton);

        var text = await webView.ReadTextAsync(ErrorPage);
        Assert.Contains("An error occurred while obfuscating the VPAX file.", text);
        Assert.Contains("The model has already been obfuscated.", text);
        Assert.Empty(Directory.GetFileSystemEntries(_folder.Path));
    });

    [Fact]
    public Task Back_StopsSave() => RunAsync(async webView =>
    {
        File.WriteAllText(_path, OldFile);
        await StartSaveAsync(webView);

        await webView.ClickAsync(BackButton);

        await _engineClient.VpaxExtractionCanceled.WithTimeout();
        await WaitForPageAsync(webView);
        Assert.False(await webView.ExistsAsync(ErrorPage));
        Assert.False(await IsDisabledAsync(webView));
        Assert.Equal(OldFile, File.ReadAllText(_path));
    });

    [Fact]
    public Task Back_LeavesOtherSavesAlone() => RunAsync(async webView =>
    {
        await StartSaveAsync(webView);
        _instanceDiscovery.Instances = [s_sales, s_budget];
        await webView.OpenReportAsync("Budget");
        await webView.WaitUntilAsync($"document.querySelectorAll('{SaveButton}').length === 2");
        await ClickInOpenTabAsync(webView, SaveButton);
        await webView.WaitUntilAsync($"document.querySelectorAll('{Notice}').length === 2");

        await ClickInOpenTabAsync(webView, BackButton);
        await _engineClient.VpaxExtractionCanceled.WithTimeout();
        await webView.WaitUntilAsync($"document.querySelectorAll('{Notice}').length === 1");
        _engineClient.IsReadingStatistics = false;

        // Both saves use the same path, so this file comes from the report that is still saving.
        await Wait.UntilAsync(() => File.Exists(_path));
        await WaitForPageAsync(webView);
    });

    [Fact]
    public Task CloseTab_KeepsSaving() => RunAsync(async webView =>
    {
        await StartSaveAsync(webView);

        await webView.CloseTabAsync();
        _engineClient.IsReadingStatistics = false;

        await Wait.UntilAsync(() => File.Exists(_path));
    });

    [Fact]
    public Task CloseTab_AllowsAnotherSaveOfSameReport() => RunAsync(async webView =>
    {
        await StartSaveAsync(webView);
        await webView.CloseTabAsync();

        await webView.OpenReportAsync("Sales");
        await webView.WaitUntilAsync($"document.querySelector('{SaveButton}') !== null");
        Assert.False(await IsDisabledAsync(webView));
        await webView.ClickAsync(SaveButton);
        await webView.WaitUntilAsync($"document.querySelector('{Notice}') !== null");

        Assert.Equal(2, _filePicker.Count);
    });

    [Fact]
    public Task OtherPage_KeepsSaving() => RunAsync(async webView =>
    {
        await StartSaveAsync(webView);

        await webView.ClickAsync("#item-DaxFormatter");
        _engineClient.IsReadingStatistics = false;

        await Wait.UntilAsync(() => File.Exists(_path));
        await webView.ClickAsync("#item-AnalyzeModel");
        await WaitForPageAsync(webView);
        Assert.False(await IsDisabledAsync(webView));
    });

    [Fact]
    public Task Sync_DisablesButton() => RunAsync(async webView =>
    {
        _engineClient.FrozenInstances = [s_sales];

        await webView.ClickAsync(AnalyzeModelPageExtensions.SyncButton);
        await webView.WaitUntilAsync("document.querySelector('.sheet.syncing') !== null");
        Assert.True(await IsDisabledAsync(webView));

        _engineClient.FrozenInstances = [];
        await WaitUntilEnabledAsync(webView);
    });

    [Fact]
    public Task Sync_KeepsButtonRightWhenSaveEndsMeanwhile() => RunAsync(async webView =>
    {
        await webView.ClickAsync(SaveButton);
        await _filePicker.Opened.WithTimeout();
        _engineClient.FrozenInstances = [s_sales];
        await webView.ClickAsync("#item-DaxFormatter");
        Assert.False(await webView.HasStateAsync(".unsupported-scene .ctrl-sync", "hidden"));
        await webView.ClickAsync(".unsupported-scene .ctrl-sync");
        await webView.WaitUntilAsync("document.querySelector('.sheet.syncing') !== null");

        _filePicker.Close(null);
        await webView.WaitUntilAsync(
            $"document.querySelector('{SaveButton}').dataset.disabledBeforeSyncing === 'false'");
        Assert.True(await IsDisabledAsync(webView));
        _engineClient.FrozenInstances = [];

        await WaitUntilEnabledAsync(webView);
    });

    [Fact]
    public Task Sync_KeepsButtonDisabledWhenReportClosesMeanwhile() => RunAsync(async webView =>
    {
        _engineClient.DaxModel = DesktopReportErrors.ConnectionFailed(new InvalidOperationException("Lost"));
        _engineClient.FrozenInstances = [s_sales];
        await webView.ClickAsync(AnalyzeModelPageExtensions.SyncButton);
        await webView.WaitUntilAsync("document.querySelector('.sheet.syncing') !== null");

        _instanceDiscovery.Instances = [];
        // The dialog asks for the list of reports, which tells the page that this one was closed.
        await webView.ClickAsync(".chrome-tabs-add");
        await webView.WaitForClosedReportAsync();
        _engineClient.FrozenInstances = [];

        await webView.WaitUntilAsync("document.querySelector('.sheet.syncing') === null");
        Assert.True(await IsDisabledAsync(webView));
    });

    [Fact]
    public async Task CloseWindow_StopsSave()
    {
        File.WriteAllText(_path, OldFile);

        await RunAsync(async webView =>
        {
            await StartSaveAsync(webView);

            webView.FindForm()!.Close();

            await _engineClient.VpaxExtractionCanceled.WithTimeout();
        });

        Assert.Equal(OldFile, File.ReadAllText(_path));
    }

    private static Task ClickInOpenTabAsync(WebViewControl webView, string selector)
    {
        return webView.ClickAsync($".sheet:not([hidden]) {selector}");
    }

    private static Task<bool> IsDisabledAsync(WebViewControl webView)
    {
        // The button is a div, so it has the attribute but not the property.
        return webView.ExistsAsync($"{SaveButton}[disabled]");
    }

    /// <summary>
    /// Waits until the Analyze Model page has nothing over it.
    /// </summary>
    private static Task WaitForPageAsync(WebViewControl webView)
    {
        return webView.WaitUntilAsync(
            $"document.querySelector('{Notice}') === null && document.querySelector('{ErrorPage}') === null");
    }

    private static Task WaitUntilEnabledAsync(WebViewControl webView)
    {
        return webView.WaitUntilAsync($"!document.querySelector('{SaveButton}').hasAttribute('disabled')");
    }

    /// <summary>
    /// Picks a file and leaves the engine reading the model.
    /// </summary>
    private async Task StartSaveAsync(WebViewControl webView)
    {
        _engineClient.IsReadingStatistics = true;
        _filePicker.Close(_path);
        await webView.ClickAsync(SaveButton);
        await webView.WaitUntilAsync($"document.querySelector('{Notice}') !== null");
        await _engineClient.VpaxExtractionStarted.WithTimeout();
    }

    private Task RunAsync(Func<WebViewControl, Task> test) => UIThread.RunAsync(async () =>
    {
        using var window = _fixture.CreateWindow();
        var webView = await window.ShowHomePageAsync();
        await webView.OpenReportAsync("Sales");
        await webView.WaitForModelAsync();

        await test(webView);
    });
}
