using System;
using System.IO;
using System.Threading.Tasks;
using Bravo.Core.PowerBI.Service;
using Bravo.Tests.PowerBI.Service;
using Bravo.Tests.Shared;
using Bravo.Tests.Shell;
using Bravo.Tests.WebView;
using Bravo.WebView;
using Xunit;
using static Bravo.Tests.Features.AnalyzeModel.AnalyzeModelPageExtensions;
using static Bravo.Tests.Shell.SceneExtensions;

namespace Bravo.Tests.Features.AnalyzeModel;

public sealed class DatasetPageTests : IAsyncLifetime
{
    private const string Email = "user@contoso.com";
    private const string SaveButton = ".analyze-model .save-vpax";

    private readonly FakeServiceAuthenticator _authenticator = new();
    private readonly FakeServiceEngineClient _engineClient = new();
    private readonly FakeFilePicker _filePicker = new();
    private readonly FakeServiceHandler _handler = new();
    private MainFormFixture _fixture = null!;

    public async ValueTask InitializeAsync()
    {
        _fixture = await MainFormFixture.StartAsync(
            filePicker: _filePicker,
            serviceAuthenticator: _authenticator,
            serviceEngineClient: _engineClient,
            serviceHandler: _handler);
    }

    public ValueTask DisposeAsync()
    {
        return _fixture.DisposeAsync();
    }

    [Fact]
    public Task Open_ShowsModel() => RunSignedInAsync(async webView =>
    {
        await webView.OpenDatasetAsync("Sales");

        await WaitForColumnCountAsync(webView, 2);
        Assert.False(await webView.HasStateAsync(SyncButton, "hidden"));
        Assert.False(await webView.HasStateAsync(SaveButton, "hidden"));
        // The dataset is open now, so the list leaves it out.
        await webView.ShowDatasetsAsync();
        await webView.WaitForDatasetsAsync("Budget");
    });

    [Fact]
    public Task Open_ShowsTablesWithoutXmlaEndpoint() => RunSignedInAsync(async webView =>
    {
        await webView.OpenDatasetAsync("Budget");

        var text = await webView.ReadTextAsync(".export-data .tabulator-table");
        Assert.Contains("Sales", text);
        Assert.Contains("12.53 M", text);
        Assert.Contains("N/A", text);
        Assert.True(await webView.ExistsAsync(".export-data .do-export[disabled]"));
        await webView.ClickAsync("#item-AnalyzeModel");
        Assert.Contains(
            "The XMLA endpoint is not supported for this dataset.",
            await webView.ReadTextAsync(".unsupported-scene"));
    });

    [Fact]
    public Task Open_ShowsNamesAsText() => RunSignedInAsync(async webView =>
    {
        // A comment that isn't closed would hide the rest of the page.
        const string Name = "R&D \"<b class='injected'>Budget</b> <!--";
        var content = SampleVpaxFile.CreateContent();
        content.DaxModel.Tables[0].Columns[0].ColumnName = new Dax.Metadata.DaxName(Name);
        _engineClient.VpaxContent = content;
        _handler.SemanticModels = [new("1", Name)];

        await webView.OpenDatasetAsync(Name);

        await WaitForColumnCountAsync(webView, 2);
        Assert.Equal(Name, await webView.EvaluateAsync("document.querySelector('.chrome-tab-title').textContent"));
        Assert.Contains(Name, await webView.ReadTextAsync(".analyze-model .tabulator-table"));
        Assert.Equal(Name, await webView.EvaluateAsync("document.querySelector('.analyze-model h1 .parent').title"));
        Assert.True(await webView.ExistsAsync(SyncButton));
        Assert.False(await webView.ExistsAsync(".injected"));
    });

    [Fact]
    public Task Open_ShowsXmlaError() => RunSignedInAsync(async webView =>
    {
        _engineClient.VpaxContent = ServiceErrors.XmlaRefused(new InvalidOperationException("The <i>cause</i>."));

        await webView.OpenDatasetAsync("Sales");

        await webView.WaitForElementAsync(".export-data .tabulator-table");
        await webView.ClickAsync("#item-AnalyzeModel");
        var text = await webView.ReadTextAsync(".unsupported-scene");
        Assert.Contains("The definition of this dataset is not available through the XMLA endpoint.", text);
        Assert.Contains("The <i>cause</i>.", text);
        Assert.True(await webView.ExistsAsync(".unsupported-scene .copy-error"));
    });

    [Fact]
    public Task Open_OffersRetryAfterFailure() => RunSignedInAsync(async webView =>
    {
        _engineClient.VpaxContent = ServiceErrors.ReadFailed(new InvalidOperationException("The cause."));

        await webView.OpenDatasetAsync("Sales");
        var text = await webView.ReadTextAsync(".error-scene");
        _engineClient.VpaxContent = SampleVpaxFile.CreateContent();
        await webView.ClickAsync(".error-scene .retry-call");

        await WaitForColumnCountAsync(webView, 2);
        Assert.Contains("Bravo cannot read the dataset.", text);
        Assert.Contains("The cause.", text);
    });

    [Fact]
    public Task Sync_UpdatesName() => RunSignedInAsync(async webView =>
    {
        await webView.OpenDatasetAsync("Sales");
        await WaitForColumnCountAsync(webView, 2);
        _handler.SemanticModels = [_handler.SemanticModels[0] with { Name = "Sales 2027" }];

        await webView.ClickAsync(SyncButton);

        await webView.WaitUntilAsync("document.querySelector('.chrome-tab-title').textContent === 'Sales 2027'");
    });

    [Fact]
    public Task Sync_KeepsModelOfDeletedDataset() => RunSignedInAsync(async webView =>
    {
        await webView.OpenDatasetAsync("Sales");
        await WaitForColumnCountAsync(webView, 2);
        _handler.SemanticModels = [];

        await webView.ClickAsync(SyncButton);

        Assert.Contains(
            "The dataset no longer exists, or the account that is signed in to Bravo does not have access to it.",
            await webView.ReadTextAsync("#dialog-error"));
        await WaitForColumnCountAsync(webView, 2);
    });

    [Fact]
    public Task Sync_KeepsModelAfterXmlaError() => RunSignedInAsync(async webView =>
    {
        await webView.OpenDatasetAsync("Sales");
        await WaitForColumnCountAsync(webView, 2);
        _engineClient.VpaxContent = ServiceErrors.XmlaRefused(new InvalidOperationException("The capacity is busy."));

        await webView.ClickAsync(SyncButton);

        Assert.Contains("The capacity is busy.", await webView.ReadTextAsync("#dialog-error"));
        await WaitForColumnCountAsync(webView, 2);
    });

    [Fact]
    public Task Sync_ShowsThatDefinitionIsNoLongerAvailable() => RunSignedInAsync(async webView =>
    {
        await webView.OpenDatasetAsync("Sales");
        await WaitForColumnCountAsync(webView, 2);
        var dataset = _handler.SemanticModels[0];
        _handler.SemanticModels = [dataset with { CapacitySkuTier = "SharedOnPremium" }];

        await webView.ClickAsync(SyncButton);
        var text = await webView.ReadTextAsync(".unsupported-scene");
        _handler.SemanticModels = [dataset];
        await webView.ClickAsync(".unsupported-scene .ctrl-sync");

        await WaitForColumnCountAsync(webView, 2);
        Assert.Contains("The XMLA endpoint is not supported for this dataset.", text);
    });

    [Fact]
    public Task Save_WritesModel() => RunSignedInAsync(async webView =>
    {
        using var folder = new TemporaryFolder();
        var path = Path.Combine(folder.Path, "Sales.vpax");
        await webView.OpenDatasetAsync("Sales");
        await WaitForColumnCountAsync(webView, 2);

        _filePicker.Close(path);
        await webView.ClickAsync(SaveButton);

        await Wait.UntilAsync(() => File.Exists(path));
        await webView.WaitForRemovalAsync(LoadingPage);
        Assert.Equal("Sales", _filePicker.SuggestedName);
        Assert.False(await webView.ExistsAsync(ErrorPage));
    });

    [Fact]
    public Task Back_StopsSaving() => RunSignedInAsync(async webView =>
    {
        using var folder = new TemporaryFolder();
        await webView.OpenDatasetAsync("Sales");
        await WaitForColumnCountAsync(webView, 2);
        _engineClient.IsWorking = true;
        _filePicker.Close(Path.Combine(folder.Path, "Sales.vpax"));
        await webView.ClickAsync(SaveButton);
        await webView.WaitForElementAsync(LoadingPage);

        await webView.GoBackAsync(LoadingPage);

        await _engineClient.Canceled.WithTimeout();
        Assert.Empty(folder.GetFileNames());
    });

    [Fact]
    public Task CloseTab_StopsReading() => RunSignedInAsync(async webView =>
    {
        _engineClient.IsWorking = true;
        await webView.OpenDatasetAsync("Sales");
        await _engineClient.Started.WithTimeout();

        await webView.ClickAsync(".chrome-tab-close");

        await _engineClient.Canceled.WithTimeout();
    });

    [Fact]
    public Task SignOut_WaitsForOperation() => RunSignedInAsync(async webView =>
    {
        _engineClient.IsWorking = true;
        await webView.OpenDatasetAsync("Sales");
        await _engineClient.Started.WithTimeout();
        await webView.ClickAsync("#ctrl-options");
        await webView.WaitForElementAsync("#dialog-options .signout");

        await webView.ClickAsync("#dialog-options .signout");

        Assert.Contains(
            "An operation on a dataset is still in progress.",
            await webView.ReadTextAsync("#dialog-error"));
        await webView.WaitForTooltipOfAccountAsync("Signed in as Contoso User");
        _engineClient.IsWorking = false;
        await WaitForColumnCountAsync(webView, 2);
        await webView.ClickAsync("#dialog-options .signout");
        await webView.WaitForTooltipOfAccountAsync("Sign In");
        // The tab keeps its data.
        await WaitForColumnCountAsync(webView, 2);
    });

    private Task RunSignedInAsync(Func<WebViewControl, Task> test)
    {
        return _fixture.RunOnHomePageAsync(async webView =>
        {
            await webView.SignInAsync(Email);

            await test(webView);
        });
    }

    private static Task WaitForColumnCountAsync(WebViewControl webView, int count)
    {
        return webView.WaitUntilAsync(
            $"document.querySelectorAll('.analyze-model .tabulator-table .tabulator-row').length === {count}");
    }
}
