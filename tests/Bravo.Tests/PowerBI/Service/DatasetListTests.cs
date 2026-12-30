using System;
using System.Linq;
using System.Net;
using System.Net.Http;
using System.Threading.Tasks;
using Bravo.Tests.Shared;
using Bravo.Tests.Shell;
using Bravo.Tests.WebView;
using Bravo.WebView;
using Xunit;
using static Bravo.Tests.PowerBI.Service.DatasetListExtensions;

namespace Bravo.Tests.PowerBI.Service;

public sealed class DatasetListTests : IAsyncLifetime
{
    private const string Email = "user@contoso.com";

    private readonly FakeServiceAuthenticator _authenticator = new();
    private readonly FakeServiceHandler _handler = new();
    private MainFormFixture _fixture = null!;

    public async ValueTask InitializeAsync()
    {
        _fixture = await MainFormFixture.StartAsync(serviceAuthenticator: _authenticator, serviceHandler: _handler);
    }

    public async ValueTask DisposeAsync()
    {
        await _fixture.DisposeAsync();
    }

    [Fact]
    public Task Show_ListsDatasetsAfterSignIn() => _fixture.RunOnHomePageAsync(async webView =>
    {
        await webView.ShowDatasetsAsync();
        await webView.WaitForElementAsync($"{List} .signin");

        await webView.ClickAsync($"{List} .signin");
        await webView.WaitForElementAsync(SignInDialogExtensions.Dialog);
        await webView.TypeEmailAsync(Email);
        await webView.ClickSignInAsync();

        await webView.WaitForDatasetsAsync("Budget|Sales");
        Assert.Contains("Ada Rossi", await webView.ReadTextAsync(List));
        Assert.Contains("Marketing", await webView.ReadTextAsync(List));
    });

    [Fact]
    public Task Show_ShowsNamesAsText() => RunWithDatasetsAsync(
        [
            new("1", "R&D <b class='injected'>Budget</b>") { WorkspaceName = "<i class='injected'>EU</i>" },
            new("2", "Red"),
        ],
        async webView =>
        {
            await webView.WaitForDatasetsAsync("R&D <b class='injected'>Budget</b>|Red");

            await SearchAsync(webView, "r&d");

            await webView.WaitForDatasetsAsync("R&D <b class='injected'>Budget</b>");
            Assert.False(await webView.ExistsAsync(".injected"));
        });

    [Fact]
    public Task Select_IgnoresDatasetOnPremises() => RunWithDatasetsAsync(
        [new("1", "Legacy") { OnPremConnectionString = "Data Source=server" }, new("2", "Sales")],
        async webView =>
        {
            await webView.SelectDatasetAsync("Sales");
            Assert.False(await webView.ExistsAsync($"{OpenButton}[disabled]"));

            await webView.SelectDatasetAsync("Legacy");

            Assert.True(await webView.ExistsAsync($"{OpenButton}[disabled]"));
            Assert.True(await webView.ExistsAsync($"{List} .row-disabled .icon-alert"));
        });

    [Fact]
    public Task Refresh_ReadsEmptyListAgain() => RunWithDatasetsAsync([], async webView =>
    {
        await webView.WaitUntilAsync(
            $"document.querySelector('{List}').innerText.includes('No datasets are available for this account.')");
        _handler.SemanticModels = [new("1", "Sales")];

        await webView.ClickAsync($"{List} .refresh");

        await webView.WaitForDatasetsAsync("Sales");
    });

    [Fact]
    public Task Search_FindsDatasetAmongThousands() => RunWithDatasetsAsync(
        [.. Enumerable.Range(1, 5_000).Select(id => new SampleSemanticModel($"{id}", $"Dataset {id}"))],
        async webView =>
        {
            await webView.WaitForElementAsync($"{List} .tabulator-row");

            await SearchAsync(webView, "dataset 4321");

            await webView.WaitForDatasetsAsync("Dataset 4321");
        });

    [Fact]
    public Task Show_OffersRetryAfterFailure() => _fixture.RunOnHomePageAsync(async webView =>
    {
        _handler.SemanticModelList = () => new HttpResponseMessage(HttpStatusCode.Forbidden)
        {
            Content = new StringContent("""{ "code": "<i class='injected'>Refused</i> user@contoso.com" }"""),
        };
        await webView.SignInAsync(Email);
        await RecordCopiedTextAsync(webView);

        await webView.ShowDatasetsAsync();
        var text = await webView.ReadTextAsync($"{List} .message");
        await webView.ClickAsync($"{List} .copy-error");
        var copiedText = await webView.EvaluateAsync("window.copiedText");
        _handler.SemanticModelList = null;
        await webView.ClickAsync($"{List} .retry");

        await webView.WaitForDatasetsAsync("Budget|Sales");
        Assert.Contains("The Power BI service denied access to this account.", text);
        Assert.Contains("Error code: <i class='injected'>Refused</i>", text);
        Assert.Contains("403 Forbidden", copiedText);
        Assert.DoesNotContain("contoso.com", copiedText);
    });

    [Fact]
    public Task Close_StopsReadingList() => _fixture.RunOnHomePageAsync(async webView =>
    {
        await webView.SignInAsync(Email);
        // The page gets no response to a canceled request, so observe the request that it sends.
        await webView.ExecuteScriptAsync("""
            {
                const fetch = window.fetch;
                window.fetch = (address, options) => {
                    if (!address.endsWith('/semantic-models')) return fetch(address, options);

                    options.signal.addEventListener('abort', () => window.isAborted = true);
                    window.isReading = true;
                    return new Promise(() => {});
                };
            }
            """);
        await webView.ShowDatasetsAsync();
        await webView.WaitUntilAsync("window.isReading === true");

        await webView.ClickAsync("#dialog-connect .button[data-action=cancel]");

        await webView.WaitUntilAsync("window.isAborted === true");
    });

    private Task RunWithDatasetsAsync(SampleSemanticModel[] datasets, Func<WebViewControl, Task> test)
    {
        return _fixture.RunOnHomePageAsync(async webView =>
        {
            _handler.SemanticModels = datasets;
            await webView.SignInAsync(Email);
            await webView.ShowDatasetsAsync();

            await test(webView);
        });
    }

    private static async Task RecordCopiedTextAsync(WebViewControl webView)
    {
        // A page can use the clipboard only while it has the focus, which a test window may not have.
        await webView.ExecuteScriptAsync(
            "navigator.clipboard.writeText = async text => { window.copiedText = text; };");
    }

    private static async Task SearchAsync(WebViewControl webView, string text)
    {
        await webView.ExecuteScriptAsync($$"""
            {
                const input = document.querySelector('{{List}} .search input');
                input.value = '{{text}}';
                input.dispatchEvent(new Event('keyup'));
            }
            """);
    }
}
