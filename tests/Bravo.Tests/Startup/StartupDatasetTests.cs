using System;
using System.Threading.Tasks;
using Bravo.Core.PowerBI.Service;
using Bravo.Core.Startup;
using Bravo.Tests.PowerBI.Service;
using Bravo.Tests.Shared;
using Bravo.Tests.Shell;
using Bravo.Tests.WebView;
using Bravo.WebView;
using Xunit;
using static Bravo.Tests.Shell.SceneExtensions;

namespace Bravo.Tests.Startup;

/// <summary>
/// Starts Bravo as Power BI Desktop does for a report with a live connection to a dataset.
/// </summary>
public sealed class StartupDatasetTests
{
    private const string Email = "user@contoso.com";

    // Power BI Desktop passes the ID of the dataset for most reports, and its name for most projects (PBIP).
    private static readonly CommandLineArguments s_salesById =
        new("pbiazure://api.powerbi.com", "11111111-0000-0000-0000-000000000000");
    private static readonly CommandLineArguments s_salesByName =
        new("powerbi://api.powerbi.com/v1.0/myorg/Finance", "Sales");

    private readonly FakeServiceAuthenticator _authenticator = new();
    private readonly FakeServiceHandler _handler = new();

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public Task Show_OpensDatasetAfterSignIn(bool byId) => RunAsync(GetSales(byId), async webView =>
    {
        await webView.CompleteSignInAsync(Email);

        await webView.WaitForTabsAsync("Sales");
        await webView.WaitForModelAsync();
    });

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public Task Show_OffersRetryAfterCanceledSignIn(bool byId) => RunAsync(GetSales(byId), async webView =>
    {
        await webView.WaitForElementAsync(SignInDialogExtensions.Dialog);
        await webView.ClickAsync($"{SignInDialogExtensions.Dialog} .ctrl-close");
        await webView.WaitForRemovalAsync(SignInDialogExtensions.Dialog);

        var text = await webView.ReadTextAsync(ErrorPage);
        await webView.WaitForTabsAsync("Untitled");
        await webView.ClickAsync($"{ErrorPage} .retry-call");
        await webView.CompleteSignInAsync(Email);

        await webView.WaitForTabsAsync("Sales");
        await webView.WaitForModelAsync();
        Assert.Contains("You are not connected to Power BI", text);
    });

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public Task Start_GoesToTabThatCouldNotOpen(bool byId) => RunSignedInAsync(async (webView, start) =>
    {
        var dataset = _handler.SemanticModels[0];
        _handler.SemanticModels = [];
        start(GetSales(byId));
        await webView.WaitForElementAsync(ErrorPage);
        start(new CommandLineArguments("pbiazure://api.powerbi.com", "Other"));
        await webView.WaitForTabsAsync("Untitled|Untitled", current: "Untitled");

        start(GetSales(byId));
        _handler.SemanticModels = [dataset];
        await webView.WaitUntilAsync("document.querySelector('.chrome-tab').hasAttribute('active')");
        await webView.ClickAsync($"{ErrorPage} .retry-call");

        await webView.WaitForTabsAsync("Sales|Untitled", current: "Sales");
    });

    [Theory]
    [InlineData("pbiazure://api.powerbi.com", "Unknown", "Power BI Desktop may be using another account.")]
    [InlineData(
        "powerbi://api.powerbi.com/v1.0/myorg/Finance",
        "Unknown",
        "Power BI Desktop may be using another account.")]
    [InlineData(
        "powerbi://api.powerbi.com/v1.0/fabrikam.com/Finance",
        "Sales",
        "This dataset is in another organization.")]
    public Task Start_ExplainsWhyDatasetCannotOpen(string server, string database, string message) =>
        RunSignedInAsync(async (webView, start) =>
        {
            start(new CommandLineArguments(server, database));

            Assert.Contains(message, await webView.ReadTextAsync(ErrorPage));
            Assert.True(await webView.ExistsAsync($"{ErrorPage} .copy-error"));
            Assert.True(await webView.ExistsAsync($"{ErrorPage} .retry-call"));
        });

    [Fact]
    public Task Start_AsksToSignInAgain() => RunSignedInAsync(async (webView, start) =>
    {
        _authenticator.SilentError = ServiceErrors.SignInRequired;

        start(s_salesByName);
        await webView.WaitForElementAsync(SignInDialogExtensions.Dialog);
        _authenticator.SilentError = null;
        await webView.ClickSignInAsync();

        await webView.WaitForTabsAsync("Sales");
        await webView.WaitForModelAsync();
    });

    [Fact]
    public Task Start_ExplainsThatNameIsNotUnique() => RunSignedInAsync(async (webView, start) =>
    {
        _handler.SemanticModels = [new("1", "Sales"), new("2", "Sales")];

        start(s_salesByName);

        Assert.Contains(
            "The workspace contains more than one dataset with this name",
            await webView.ReadTextAsync(ErrorPage));
    });

    [Fact]
    public Task Start_ShowsTablesWithoutXmlaEndpoint() => RunSignedInAsync(async (webView, start) =>
    {
        start(new CommandLineArguments("powerbi://api.powerbi.com/v1.0/myorg/Marketing", "Budget"));

        Assert.Contains("12.53 M", await webView.ReadTextAsync(".export-data .tabulator-table"));
        await webView.WaitForTabsAsync("Budget");
    });

    [Fact]
    public Task Start_GoesToOpenDataset() => RunSignedInAsync(async (webView, start) =>
    {
        await webView.OpenDatasetAsync("Sales");
        await webView.WaitForModelAsync();
        await webView.OpenDatasetAsync("Budget");
        await webView.WaitForTabsAsync("Sales|Budget", current: "Budget");

        start(s_salesById);
        await webView.WaitForTabsAsync("Sales|Budget", current: "Sales");

        await webView.ClickTabAsync("Budget");
        await webView.WaitForTabsAsync("Sales|Budget", current: "Budget");
        start(s_salesByName);
        await webView.WaitForTabsAsync("Sales|Budget", current: "Sales");
        await webView.WaitForModelAsync();
    });

    [Fact]
    public Task Start_ShowsNamesAsText() => RunSignedInAsync(async (webView, start) =>
    {
        const string Name = "R&D \"<b class='injected'>Budget</b> <!--";
        _handler.SemanticModels = [new("1", Name) { WorkspaceName = Name }];

        start(new CommandLineArguments($"powerbi://api.powerbi.com/v1.0/myorg/{Uri.EscapeDataString(Name)}", Name));

        await webView.WaitForModelAsync();
        Assert.Equal(Name, await webView.EvaluateAsync("document.querySelector('.chrome-tab-title').textContent"));
        Assert.False(await webView.ExistsAsync(".injected"));
    });

    private static CommandLineArguments GetSales(bool byId)
    {
        return byId ? s_salesById : s_salesByName;
    }

    private async Task RunAsync(CommandLineArguments arguments, Func<WebViewControl, Task> test)
    {
        await using var fixture = await StartAsync(arguments);

        await fixture.RunOnHomePageAsync(test);
    }

    private async Task RunSignedInAsync(Func<WebViewControl, Action<CommandLineArguments>, Task> test)
    {
        await using var fixture = await StartAsync(CommandLineArguments.None);

        await fixture.RunOnHomePageAsync(async webView =>
        {
            await webView.SignInAsync(Email);

            await test(webView, arguments => fixture.Start(arguments));
        });
    }

    private Task<MainFormFixture> StartAsync(CommandLineArguments arguments)
    {
        return MainFormFixture.StartAsync(
            serviceAuthenticator: _authenticator,
            serviceHandler: _handler,
            arguments: arguments);
    }
}
