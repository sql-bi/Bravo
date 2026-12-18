using System;
using System.IO;
using System.Linq;
using System.Text;
using System.Text.Json;
using System.Threading.Tasks;
using Bravo.Core.Tests.Features.AnalyzeModel;
using Bravo.Shell;
using Bravo.Tests.Fakes;
using Bravo.Tests.Shell;
using Bravo.Tests.WebView;
using Bravo.WebView;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;
using Microsoft.Web.WebView2.Core;
using Xunit;

namespace Bravo.Tests.WebUI;

public sealed class WebUITests(MainFormFixture fixture) : IClassFixture<MainFormFixture>
{
    // Markup that runs script if the page parses it, whether in an element or in an attribute in either kind of quotes.
    private const string Markup = "\"'><img src=x data-injected onerror=\"document.title = 'injected'\">&amp;";

    private readonly MainFormFixture _fixture = fixture;

    [Theory]
    [InlineData("A&B.vpax")]
    [InlineData(Markup + ".vpax")]
    public Task Drop_VpaxFile_ShowsFileNameAsText(string fileName) => UIThread.RunAsync(async () =>
    {
        using var window = CreateWindow();
        var webView = await ShowPageAsync(window);
        using var file = TemporaryVpaxFile.Create(CreateDaxModel("Sales", "Amount"));

        await DropFileAsync(webView, file.Path, fileName);
        await webView.WaitUntilAsync("document.querySelector('.analyze-model .tabulator-row') !== null");

        Assert.Equal(fileName, await webView.EvaluateAsync(Title(".chrome-tab[active]")));
        Assert.Equal(fileName, await webView.EvaluateAsync(Text(".chrome-tab[active] .chrome-tab-title")));
        Assert.Equal(fileName, await webView.EvaluateAsync(Title(".breadcrumb .parent")));
        Assert.Equal(fileName, await webView.EvaluateAsync(Text(".breadcrumb .parent")));
        await AssertNothingInjectedAsync(webView);
    });

    [Fact]
    public Task Drop_VpaxFile_ShowsTableAndColumnNamesAsText() => UIThread.RunAsync(async () =>
    {
        var tableName = "Sales " + Markup;
        var columnName = "Amount " + Markup;
        using var window = CreateWindow();
        var webView = await ShowPageAsync(window);
        using var file = TemporaryVpaxFile.Create(CreateDaxModel(tableName, columnName));

        await DropFileAsync(webView, file.Path, "Sales.vpax");
        await webView.WaitUntilAsync("document.querySelector('.analyze-model .tabulator-row') !== null");

        Assert.Equal(columnName, await webView.EvaluateAsync(Text(Cell("columnName"))));
        Assert.Equal(tableName, await webView.EvaluateAsync(Text(Cell("tableName"))));
        Assert.Equal(columnName, await ShowTooltipAsync(webView, "columnName"));
        await webView.ExecuteScriptAsync("document.querySelector('.analyze-model .group-by-table').click()");
        await webView.WaitUntilAsync("document.querySelector('.analyze-model .tabulator-tree-level-0') !== null");
        Assert.Equal(tableName, await webView.EvaluateAsync(Text(Cell("columnName"))));
        await AssertNothingInjectedAsync(webView);
    });

    [Fact]
    public Task Drop_FileThatFails_ShowsErrorAsText() => UIThread.RunAsync(async () =>
    {
        using var window = CreateWindow();
        var webView = await ShowPageAsync(window);
        // The host never puts markup into these members, so the test answers the page's call itself.
        var problem = JsonSerializer.Serialize(new { title = Markup, status = 500, detail = Markup, traceId = Markup });
        var address = new Uri(_fixture.Address, "api/vpax/analyze").AbsoluteUri;
        webView.CoreWebView2.AddWebResourceRequestedFilter(address, CoreWebView2WebResourceContext.All);
        webView.CoreWebView2.WebResourceRequested += (_, e) =>
        {
            e.Response = webView.CoreWebView2.Environment.CreateWebResourceResponse(
                new MemoryStream(Encoding.UTF8.GetBytes(problem)),
                500,
                "Internal Server Error",
                "Content-Type: application/problem+json");
        };
        using var file = TemporaryVpaxFile.Create(CreateDaxModel("Sales", "Amount"));

        await DropFileAsync(webView, file.Path, "Sales.vpax");
        await webView.WaitUntilAsync("document.querySelector('.error-scene .message') !== null");

        // The page ends a title that has no period with one.
        Assert.Equal(Markup + ".", await webView.EvaluateAsync(Text(".error-scene .message")));
        Assert.Equal(Markup, await webView.EvaluateAsync(Text(".error-scene .details-text")));
        Assert.EndsWith(": " + Markup, await webView.EvaluateAsync(Text(".error-scene .context")));
        var logEntry = await webView.EvaluateAsync(Text("#diagnostics .log .item:last-child .name"));
        Assert.EndsWith(": " + Markup + ".", logEntry);
        await AssertNothingInjectedAsync(webView);
    });

    [Fact]
    public Task ContentSecurityPolicy_BlocksScriptInMarkupThatGetsIn() => UIThread.RunAsync(async () =>
    {
        using var window = CreateWindow();
        var webView = await ShowPageAsync(window);

        await webView.ExecuteScriptAsync(
            $"document.body.insertAdjacentHTML('beforeend', {JsonSerializer.Serialize(Markup)})");
        await webView.WaitUntilAsync("policyViolations.includes('script-src-attr')");

        Assert.Equal("Bravo for Power BI", await webView.EvaluateAsync("document.title"));
    });

    private static async Task AssertNothingInjectedAsync(WebViewControl webView)
    {
        Assert.Equal("true", await webView.ExecuteScriptAsync("document.querySelector('[data-injected]') === null"));
        Assert.Equal("Bravo for Power BI", await webView.EvaluateAsync("document.title"));
        Assert.Equal("[]", await webView.EvaluateAsync("JSON.stringify(policyViolations)"));
    }

    private static string Cell(string field)
    {
        return $".analyze-model .tabulator-cell[tabulator-field={field}]";
    }

    private static Dax.Metadata.Model CreateDaxModel(string tableName, string columnName)
    {
        var daxModel = new Dax.Metadata.Model();
        var daxTable = new Dax.Metadata.Table(daxModel)
        {
            TableName = new Dax.Metadata.DaxName(tableName),
            RowsCount = 1000,
        };
        daxTable.Columns.Add(new Dax.Metadata.Column(daxTable)
        {
            ColumnName = new Dax.Metadata.DaxName(columnName),
            DataType = "Decimal",
            ColumnCardinality = 500,
            DictionarySize = 3000,
            // An unreferenced column shows an icon next to its name.
            IsReferenced = false,
        });
        daxModel.Tables.Add(daxTable);

        return daxModel;
    }

    private static Task DropFileAsync(WebViewControl webView, string path, string fileName)
    {
        var content = JsonSerializer.Serialize(Convert.ToBase64String(File.ReadAllBytes(path)));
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


    private static async Task<WebViewControl> ShowPageAsync(MainForm window)
    {
        var webView = window.Controls.OfType<WebViewControl>().Single();
        var completed = await webView.NavigateAsync(window.Show);
        Assert.True(completed.IsSuccess);

        // The page loads again, so that the record of policy violations covers its start too.
        await webView.CoreWebView2.AddScriptToExecuteOnDocumentCreatedAsync(
            "window.policyViolations = []; document.addEventListener('securitypolicyviolation', "
                + "e => policyViolations.push(e.effectiveDirective));");
        completed = await webView.NavigateAsync(webView.Reload);
        Assert.True(completed.IsSuccess);
        await webView.WaitUntilAsync("document.querySelector('.welcome') !== null");

        return webView;
    }

    private static async Task<string?> ShowTooltipAsync(WebViewControl webView, string field)
    {
        await webView.ExecuteScriptAsync($$"""
            {
                const cell = document.querySelector({{JsonSerializer.Serialize(Cell(field))}});
                const bounds = cell.getBoundingClientRect();
                const options = { bubbles: true, clientX: bounds.left + 5, clientY: bounds.top + 5 };
                cell.dispatchEvent(new MouseEvent('mousemove', options));
            }
            """);
        await webView.WaitUntilAsync("document.querySelector('.tabulator-tooltip') !== null");

        return await webView.EvaluateAsync(Text(".tabulator-tooltip"));
    }

    private static string Text(string selector)
    {
        return $"document.querySelector({JsonSerializer.Serialize(selector)}).textContent.trim()";
    }

    private static string Title(string selector)
    {
        return $"document.querySelector({JsonSerializer.Serialize(selector)}).title";
    }

    private MainForm CreateWindow()
    {
        var options = new MainFormOptions();
        options.CreationProperties.UserDataFolder = _fixture.CreateUserDataFolder();

        return ActivatorUtilities.CreateInstance<MainForm>(
            _fixture.Services,
            Options.Create(options),
            new FakeDialogService());
    }
}
