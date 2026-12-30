using System;
using System.Threading.Tasks;
using Bravo.Core.PowerBI.Service;
using Bravo.Tests.PowerBI.Service;
using Bravo.Tests.Shared;
using Bravo.Tests.Shell;
using Bravo.Tests.WebView;
using Bravo.WebView;
using Xunit;
using static Bravo.Tests.Features.FormatDax.FormatDaxPageExtensions;
using static Bravo.Tests.Shell.SceneExtensions;

namespace Bravo.Tests.Features.FormatDax;

/// <summary>
/// Tests what is different when the measures belong to a dataset of the Power BI service.
/// </summary>
public sealed class FormatDatasetTests : IAsyncLifetime
{
    private const string Dialog = "#dialog-confirm-format-dataset";
    private const string FormattedTotal = "\nSUM ( Sales[Amount] )";
    private const string OriginalTotal = "SUM(Sales[Amount])";

    private readonly FakeDaxFormatterClient _daxFormatterClient = new();
    private readonly FakeServiceEngineClient _engineClient = new();
    private readonly FakeServiceHandler _handler = new();
    private MainFormFixture _fixture = null!;

    private string TotalExpression => _engineClient.Measures["Total Amount"].Expression;

    public async ValueTask InitializeAsync()
    {
        _fixture = await MainFormFixture.StartAsync(
            daxFormatterClient: _daxFormatterClient,
            serviceAuthenticator: new FakeServiceAuthenticator(),
            serviceEngineClient: _engineClient,
            serviceHandler: _handler);
    }

    public ValueTask DisposeAsync()
    {
        return _fixture.DisposeAsync();
    }

    [Fact]
    public Task Click_AsksBeforeItSendsOrWritesAnything() => RunAsync(async webView =>
    {
        await ClickFormatSelectedAsync(webView);

        Assert.StartsWith(
            "The selected measures will be changed in the dataset Sales of the workspace Finance.",
            await webView.ReadTextAsync($"{Dialog} .content"));
        await webView.ClickAsync($"{Dialog} .button[data-action=cancel]");
        await webView.WaitForRemovalAsync(Dialog);
        await _daxFormatterClient.AssertNothingElseIsSentAsync(0);
        Assert.Equal(OriginalTotal, TotalExpression);
        await webView.WaitForSelectionAsync(1);

        await webView.ClickAsync(FormatSelected);
        await ConfirmAsync(webView);

        await webView.WaitForElementAsync(SuccessPage);
        Assert.Equal(FormattedTotal, TotalExpression);
        await webView.DismissAsync();
        await webView.WaitForStatusAsync("Total Amount", "icon-completed");
        Assert.True(await webView.HasStateAsync($"{Page} .read-only-reason", "hidden"));
    });

    [Fact]
    public Task Click_StopsAskingIfUserWantsIt() => RunAsync(async webView =>
    {
        await ClickFormatSelectedAsync(webView);
        await webView.ClickAsync($"{Dialog} .remember");
        await ConfirmAsync(webView);
        await webView.WaitForElementAsync(SuccessPage);
        await webView.DismissAsync();
        await webView.WaitForRemovalAsync(Dialog);

        await webView.ClickCheckboxAsync("Average Amount");
        await webView.ClickAsync(FormatSelected);

        await webView.WaitForElementAsync(SuccessPage);
        Assert.Equal("\nAVERAGE ( Sales[Amount] )", _engineClient.Measures["Average Amount"].Expression);
    });

    [Fact]
    public async Task Click_ShowsNamesAsText()
    {
        const string Name = "R&D <b class='injected'>Budget</b>";
        _handler.SemanticModels =
        [
            new("1", Name)
            {
                WorkspaceName = Name,
            },
        ];

        await RunAsync(
            async webView =>
            {
                await ClickFormatSelectedAsync(webView);

                Assert.StartsWith(
                    $"The selected measures will be changed in the dataset {Name} of the workspace {Name}.",
                    await webView.ReadTextAsync($"{Dialog} .content"));
                Assert.False(await webView.ExistsAsync(".injected"));
            },
            Name);
    }

    [Fact]
    public Task Back_ReturnsToListIfNothingIsWritten() => RunAsync(async webView =>
    {
        await StartUpdateAsync(webView);

        await webView.GoBackAsync(LoadingPage);

        await _engineClient.UpdateCanceled.WithTimeout();
        await webView.WaitForSelectionAsync(1);
        Assert.False(await webView.ExistsAsync(ErrorPage));
        Assert.Equal(OriginalTotal, TotalExpression);
    });

    [Fact]
    public Task Click_ShowsWhyServiceRefusesChanges() => RunAsync(async webView =>
    {
        _engineClient.UpdateFailure = ServiceErrors.UpdateFailed(new InvalidOperationException("Read-only mode."));

        await ClickFormatSelectedAsync(webView);
        await ConfirmAsync(webView);

        Assert.Equal(
            "The Power BI service did not accept the changes.",
            await webView.ReadTextAsync($"{ErrorPage} .message"));
        Assert.Equal("Read-only mode.", await webView.ReadTextAsync($"{ErrorPage} .details-text"));
    });

    [Fact]
    public Task Click_NeverRepeatsUpdateAfterSignIn() => RunAsync(async webView =>
    {
        _engineClient.UpdateFailure = ServiceErrors.SignInRequired;

        await ClickFormatSelectedAsync(webView);
        await ConfirmAsync(webView);

        Assert.Contains("please sign in to proceed", await webView.ReadTextAsync($"{ErrorPage} .message"));
        Assert.False(await webView.ExistsAsync("#dialog-power-bi-signin"));
    });

    [Fact]
    public Task Open_SaysThatEndpointIsReadOnly()
    {
        _handler.SemanticModels = [_handler.SemanticModels[0] with { XmlaEndpointSettings = 1 }];

        return RunAsync(async webView =>
        {
            Assert.False(await webView.ExistsAsync(HeaderCheckbox));
            Assert.True(await webView.ExistsAsync($"{FormatSelected}[disabled]"));
            Assert.True(await webView.ExistsAsync($"{Page} .show-if-limited:not([hidden])"));
            Assert.Equal(
                "The connection to this database is read-only.",
                await webView.ReadTextAsync($"{Page} .read-only-reason:not([hidden])"));
            // The previews change nothing, so they still work.
            await webView.OpenPreviewAsync("Total Amount");
            await webView.ClickAsync(Preview);
            await webView.WaitForCodeAsync("formatted", "SUM ( Sales[Amount] )");
        });
    }

    private static async Task ClickFormatSelectedAsync(WebViewControl webView)
    {
        await webView.ClickCheckboxAsync("Total Amount");
        await webView.WaitForSelectionAsync(1);
        await webView.ClickAsync(FormatSelected);
        await webView.WaitForElementAsync(Dialog);
    }

    private static async Task ConfirmAsync(WebViewControl webView)
    {
        await webView.WaitForElementAsync(Dialog);
        await webView.ClickAsync($"{Dialog} .button[data-action=ok]");
    }

    /// <summary>
    /// Leaves the engine waiting before it saves the measures.
    /// </summary>
    private async Task StartUpdateAsync(WebViewControl webView)
    {
        _engineClient.IsRefreshing = true;
        await ClickFormatSelectedAsync(webView);
        await ConfirmAsync(webView);
        await _engineClient.UpdateStarted.WithTimeout();
    }

    private Task RunAsync(Func<WebViewControl, Task> test, string dataset = "Sales")
    {
        return _fixture.RunOnHomePageAsync(async webView =>
        {
            await webView.SignInAsync("user@contoso.com");
            await webView.OpenDatasetAsync(dataset);
            await webView.WaitForElementAsync(".analyze-model .tabulator-table");
            await webView.OpenFormatDaxAsync(ReportMeasures);

            await test(webView);
        });
    }
}
