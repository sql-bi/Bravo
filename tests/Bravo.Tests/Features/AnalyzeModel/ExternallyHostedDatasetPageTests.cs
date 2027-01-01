using System;
using System.Linq;
using System.Threading.Tasks;
using Bravo.Core.AnalysisServices;
using Bravo.Tests.PowerBI.Service;
using Bravo.Tests.Shared;
using Bravo.Tests.Shell;
using Bravo.Tests.WebView;
using Bravo.WebView;
using Xunit;

namespace Bravo.Tests.Features.AnalyzeModel;

/// <summary>
/// Tests the datasets that an Analysis Services server hosts instead of the Power BI service.
/// </summary>
public sealed class ExternallyHostedDatasetPageTests : IAsyncLifetime
{
    private const string Email = "user@contoso.com";
    private const string SyncButton = ".analyze-model .ctrl-sync:not([disabled])";

    private readonly FakeAnalysisServicesEngineClient _engineClient = new();
    private readonly FakeServiceHandler _handler = new()
    {
        SemanticModels =
        [
            new("1", "Legacy") { OnPremConnectionString = "Data Source=server;Initial Catalog=Legacy" },
            new("2", "Copy") { OnPremConnectionString = "Data Source=server;Initial Catalog=Legacy" },
        ],
    };
    private MainFormFixture _fixture = null!;

    public async ValueTask InitializeAsync()
    {
        _fixture = await MainFormFixture.StartAsync(
            serviceAuthenticator: new FakeServiceAuthenticator(),
            serviceHandler: _handler,
            analysisServicesEngineClient: _engineClient);
    }

    public ValueTask DisposeAsync()
    {
        return _fixture.DisposeAsync();
    }

    [Fact]
    public Task Open_ConnectsToServer() => RunWithDatasetAsync(webView =>
    {
        Assert.StartsWith(
            "Data Source=server;Initial Catalog=Legacy;",
            _engineClient.Models[0].CreateConnectionString("Bravo-1"));

        return Task.CompletedTask;
    });

    [Fact]
    public Task Open_GivesEachDatasetItsTab() => RunWithDatasetAsync(async webView =>
    {
        // Both have the same model.
        await webView.OpenDatasetAsync("Copy");

        await webView.WaitForTabsAsync("Legacy|Copy", current: "Copy");
    });

    [Fact]
    public Task Sync_FindsServerAgain() => RunWithDatasetAsync(async webView =>
    {
        _handler.SemanticModels =
            [new("1", "Legacy 2027") { OnPremConnectionString = "Data Source=new;Initial Catalog=Legacy" }];

        await webView.ClickAsync(SyncButton);

        await webView.WaitForTabsAsync("Legacy 2027");
        Assert.StartsWith("Data Source=new;", _engineClient.Models.Last().CreateConnectionString("Bravo-1"));
    });

    [Fact]
    public Task SignOut_LeavesModelUsable() => RunWithDatasetAsync(async webView =>
    {
        await webView.ClickAsync("#ctrl-options");
        await webView.WaitForElementAsync("#dialog-options .signout");
        await webView.ClickAsync("#dialog-options .signout");
        await webView.WaitForTooltipOfAccountAsync("Sign In");
        await webView.ClickAsync("#dialog-options .button[data-action=ok]");
        await webView.WaitForRemovalAsync("#dialog-options");

        await webView.ClickAsync("#item-ExportData");
        await webView.WaitForElementAsync(".export-data .tabulator-row");
        await webView.ClickAsync("#item-AnalyzeModel");
        // Only this needs the account again.
        await webView.ClickAsync(SyncButton);

        await webView.CompleteSignInAsync(Email);
        await Wait.UntilAsync(() => _engineClient.Models.Count == 2);
    });

    [Fact]
    public Task Sync_KeepsModelAfterFailure() => RunWithDatasetAsync(async webView =>
    {
        _engineClient.Content = AnalysisServicesErrors.ConnectionFailed(new InvalidOperationException("The cause."));

        await webView.ClickAsync(SyncButton);

        Assert.Contains("The cause.", await webView.ReadTextAsync("#dialog-error"));
        await webView.WaitForModelAsync();
    });

    /// <summary>
    /// Runs a test with the first dataset open.
    /// </summary>
    private Task RunWithDatasetAsync(Func<WebViewControl, Task> test)
    {
        return _fixture.RunOnHomePageAsync(async webView =>
        {
            await webView.SignInAsync(Email);
            await webView.OpenDatasetAsync("Legacy");
            await webView.WaitForModelAsync();
            await webView.WaitForTabsAsync("Legacy");

            await test(webView);
        });
    }
}
