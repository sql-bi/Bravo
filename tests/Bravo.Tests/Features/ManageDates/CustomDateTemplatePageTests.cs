using System;
using System.IO;
using System.Linq;
using System.Text.Json;
using System.Threading.Tasks;
using Bravo.Core.Features.ManageDates;
using Bravo.Core.Policies;
using Bravo.Core.PowerBI.Desktop;
using Bravo.Tests.Shared;
using Bravo.Tests.Shell;
using Bravo.Tests.WebView;
using Bravo.WebView;
using Xunit;
using static Bravo.Tests.Features.ManageDates.ManageDatesPageExtensions;

namespace Bravo.Tests.Features.ManageDates;

/// <summary>
/// Tests the templates of the user and of the organization, in the options and on the Manage Dates page.
/// </summary>
public sealed class CustomDateTemplatePageTests : IAsyncLifetime
{
    private const string Compatible = "This model is compatible with the Manage Dates feature.";
    private const string CreateDialog = "#dialog-create-template";
    private const string EditorDialog = "#dialog-vscode";
    private const string HasDateTables = "This model already contains some date tables compatible with Bravo.";
    private const string Tab = "#body-dev";

    private static readonly DesktopInstance s_sales = new(100, 1000, 50000, "Sales");

    private readonly FakeDesktopEngineClient _engineClient = new();
    private readonly FakeFileLauncher _fileLauncher = new();
    private readonly FakeFilePicker _filePicker = new();
    private readonly TemporaryFolder _folder = new();
    private readonly string _organizationFolder;
    private MainFormFixture _fixture = null!;

    public CustomDateTemplatePageTests()
    {
        _organizationFolder = Path.Combine(_folder.Path, "Organization");
        SampleDateTemplate.SavePackage(_organizationFolder, "Contoso");
    }

    private UserDateTemplates UserTemplates => new(_fixture.SettingsFile);

    public async ValueTask InitializeAsync()
    {
        var policies = new ApplicationPolicies
        {
            CustomTemplatesOrganizationRepositoryPath = _organizationFolder,
        };
        _fixture = await MainFormFixture.StartAsync(
            new FakePolicyReader(policies),
            new FakeDesktopInstanceDiscovery(s_sales),
            _engineClient,
            _filePicker,
            fileLauncher: _fileLauncher);
    }

    public async ValueTask DisposeAsync()
    {
        await _fixture.DisposeAsync();
        _folder.Dispose();
    }

    [Fact]
    public Task Tab_ShowsTemplatesAndReasons()
    {
        AddTemplate(SampleDateTemplate.SaveWorkspace(_folder.Path, "My.Template", "My"), "My");
        AddTemplate(SampleDateTemplate.SaveFile(_folder.Path, "Damaged.package.json", "{"), "R&D <b>dates</b>");
        AddTemplate(@"C:\Gone\Gone.package.json", "Gone");

        return _fixture.RunOnHomePageAsync(async webView =>
        {
            await OpenTabAsync(webView);

            Assert.Equal(
                ["Contoso|Organization", "My|User", "R&D <b>dates</b>|User", "Gone|User"],
                await ReadRowsAsync(webView));
            Assert.Equal(
                Path.Combine(_organizationFolder, "Contoso.package.json"),
                await ReadTooltipAsync(webView, "Contoso"));
            Assert.Equal(Path.Combine(_folder.Path, "My.Template"), await ReadTooltipAsync(webView, "My"));
            Assert.StartsWith(
                "Bravo cannot read this date template.",
                await ReadTooltipAsync(webView, "R&D <b>dates</b>"));
            Assert.Equal("This template is no longer available.", await ReadTooltipAsync(webView, "Gone"));
            Assert.Equal("", await ReadActionsAsync(webView, "Contoso"));
            Assert.Equal("edit-template|show-folder|remove-template", await ReadActionsAsync(webView, "My"));
            Assert.Equal("show-folder|remove-template", await ReadActionsAsync(webView, "R&D <b>dates</b>"));
            Assert.Equal("remove-template", await ReadActionsAsync(webView, "Gone"));
            Assert.True(await webView.HasStateAsync($"{Tab} .templates-notice", "hidden"));

            await ClickActionAsync(webView, "My", "show-folder");
            await Wait.UntilAsync(() => _fileLauncher.Folders.Count == 1);
            Assert.Equal([Path.Combine(_folder.Path, "My.Template")], _fileLauncher.Folders);
        });
    }

    /// <summary>
    /// In Bravo 1.x, removing the second template removed the first one from the settings file.
    /// </summary>
    [Fact]
    public Task Remove_AsksAndRemovesOnlyThatTemplate()
    {
        const string Name = "<b>Same</b> & name";
        AddTemplate(@"C:\Templates\A.package.json", Name);
        AddTemplate(@"C:\Templates\B.package.json", "Other");

        return _fixture.RunOnHomePageAsync(async webView =>
        {
            await OpenTabAsync(webView);

            await ClickActionAsync(webView, Name, "remove-template");
            Assert.Contains(
                $"The template {Name} will be removed from this list",
                await webView.ReadTextAsync("#dialog-confirm-remove-template .content"));
            await webView.ClickAsync("#dialog-confirm-remove-template [data-action=\"cancel\"]");
            await webView.WaitForRemovalAsync("#dialog-confirm-remove-template");
            Assert.Equal(2, UserTemplates.Read().Count);

            await ClickActionAsync(webView, Name, "remove-template");
            await webView.ClickAsync("#dialog-confirm-remove-template [data-action=\"ok\"]");

            await WaitForRowsAsync(webView, "Contoso|Organization", "Other|User");
            Assert.Equal(@"C:\Templates\B.package.json", Assert.Single(UserTemplates.Read()).Path);
        });
    }

    [Fact]
    public Task Browse_ShowsWhyFileIsNotTemplate()
    {
        _filePicker.Close(SampleDateTemplate.SaveFile(_folder.Path, "Other.package.json", """{ "name": "app" }"""));

        return _fixture.RunOnHomePageAsync(async webView =>
        {
            await OpenTabAsync(webView);

            await webView.ClickAsync($"{Tab} .browse-templates");

            Assert.Contains(
                "Bravo cannot read this date template.",
                await webView.ReadTextAsync("#dialog-error .message"));
            Assert.Equal(["Contoso|Organization"], await ReadRowsAsync(webView));
            Assert.Empty(UserTemplates.Read());
        });
    }

    [Fact]
    public Task Create_CreatesWorkspaceAndOpensIt()
    {
        _filePicker.Close(_folder.Path);

        return _fixture.RunOnHomePageAsync(async webView =>
        {
            await OpenTabAsync(webView);
            await webView.ClickAsync($"{Tab} .create-template");
            await webView.WaitForElementAsync($"{CreateDialog} option");
            Assert.Equal(
                "Standard|Standard - Fiscal|Monthly|Monthly - Fiscal|Custom|Custom - Fiscal|Weekly",
                await webView.EvaluateAsync(
                    $"[...document.querySelectorAll('{CreateDialog} option')].map(option => option.text).join('|')"));
            await EnterNameAsync(webView, " ");
            Assert.True(await webView.ExistsAsync($"{CreateDialog} [data-action=\"ok\"][disabled]"));
            await EnterNameAsync(webView, "R&D");
            await webView.ExecuteScriptAsync(
                $"{{ const list = document.querySelector('{CreateDialog} .template-model'); list.value = 'Config-07'; "
                    + "list.dispatchEvent(new Event('change')); }");

            await webView.ClickAsync($"{CreateDialog} [data-action=\"ok\"]");

            await webView.WaitForElementAsync(EditorDialog);
            await webView.ClickAsync($"{EditorDialog} [data-action=\"ok\"]");
            await Wait.UntilAsync(() => _fileLauncher.Files.Count == 1);
            var folder = Path.Combine(_folder.Path, "R&D");
            Assert.Equal([Path.Combine(folder, "R&D.code-workspace")], _fileLauncher.Files);
            Assert.True(File.Exists(Path.Combine(folder, "src", "Config-07.template.json")));
            await WaitForRowsAsync(webView, "Contoso|Organization", "R&D|User");
            Assert.Equal("edit-template|show-folder|remove-template", await ReadActionsAsync(webView, "R&D"));
        });
    }

    [Fact]
    public Task Create_ShowsWhyItFails()
    {
        Directory.CreateDirectory(Path.Combine(_folder.Path, "Sales"));
        _filePicker.Close(_folder.Path);

        return _fixture.RunOnHomePageAsync(async webView =>
        {
            await OpenTabAsync(webView);
            await webView.ClickAsync($"{Tab} .create-template");
            await webView.WaitForElementAsync($"{CreateDialog} option");
            await EnterNameAsync(webView, "Sales");

            await webView.ClickAsync($"{CreateDialog} [data-action=\"ok\"]");

            Assert.Contains(
                "Bravo does not overwrite it.",
                await webView.ReadTextAsync("#dialog-error .message"));
            Assert.Equal(["Contoso|Organization"], await ReadRowsAsync(webView));
        });
    }

    [Fact]
    public Task Edit_OpensWorkspaceOfThatTemplate()
    {
        AddTemplate(SampleDateTemplate.SaveWorkspace(_folder.Path, "Budget", "Budget"), "Budget");
        AddTemplate(SampleDateTemplate.SaveWorkspace(_folder.Path, "My.Template", "My"), "My");

        return _fixture.RunOnHomePageAsync(async webView =>
        {
            await OpenTabAsync(webView);

            await ClickActionAsync(webView, "My", "edit-template");
            Assert.Contains(
                "requires the Bravo Template Editor extension",
                await webView.ReadTextAsync($"{EditorDialog} .content"));
            await webView.ClickAsync($"{EditorDialog} [data-action=\"ok\"]");

            await Wait.UntilAsync(() => _fileLauncher.Files.Count == 1);
            var folder = Path.Combine(_folder.Path, "My.Template");
            Assert.Equal([Path.Combine(folder, "My.code-workspace")], _fileLauncher.Files);
            Assert.True(File.Exists(Path.Combine(folder, "bravo-config.json")));
        });
    }

    /// <summary>
    /// The user has already chosen some options, and goes to the options of Bravo through the link on the page.
    /// </summary>
    [Fact]
    public Task Add_UpdatesOpenPageAndKeepsChoices()
    {
        _filePicker.Close(SampleDateTemplate.SavePackage(_folder.Path, "Sales", "Config-07"));

        return RunOnManageDatesAsync(async webView =>
        {
            Assert.Equal(["Standard", "Contoso (Organization)", "(Browse...)"], await ReadTemplatesAsync(webView));
            await webView.ChangeDateOptionAsync("datetablename", "Calendar");
            await webView.ChangeDateOptionAsync("configurationindex", "7");

            await webView.ClickAsync($"{Page} .manage-templates");
            await WaitForRowsAsync(webView, "Contoso|Organization");
            await webView.ClickAsync($"{Tab} .browse-templates");

            await WaitForTemplatesAsync(webView, "Standard", "Contoso (Organization)", "Sales (User)", "(Browse...)");
            await WaitForRowsAsync(webView, "Contoso|Organization", "Sales|User");
            Assert.Equal("Contoso (Organization)", await webView.ReadDateOptionAsync("configurationindex"));
            Assert.Equal("Calendar", await webView.ReadDateOptionAsync("datetablename"));
            await webView.ChangeDateOptionAsync("configurationindex", "8");
            Assert.Equal("4-4-5", await webView.ReadDateOptionAsync("defaults-quarterweektype"));
            await webView.WaitForElementAsync($"{Page} .sample-data [tabulator-field=\"Fiscal Week\"]");
        });
    }

    [Fact]
    public Task Switch_HidesOnlyTemplatesOfUser()
    {
        AddTemplate(SampleDateTemplate.SavePackage(_folder.Path, "Sales"), "Sales");

        return RunOnManageDatesAsync(async webView =>
        {
            await webView.ChangeDateOptionAsync("datetablename", "Calendar");
            await webView.ClickAsync($"{Page} .manage-templates");
            await webView.WaitForElementAsync("#customtemplatesenabled .listener");

            await webView.ClickAsync("#customtemplatesenabled .listener");

            await WaitForTemplatesAsync(webView, "Standard", "Contoso (Organization)");
            Assert.Equal("Calendar", await webView.ReadDateOptionAsync("datetablename"));

            await webView.ClickAsync("#customtemplatesenabled .listener");
            await WaitForTemplatesAsync(webView, "Standard", "Contoso (Organization)", "Sales (User)", "(Browse...)");

            // The chosen template goes away, so the page starts again.
            await webView.ChangeDateOptionAsync("configurationindex", "8");
            await webView.ClickAsync("#customtemplatesenabled .listener");
            await WaitForTemplatesAsync(webView, "Standard", "Contoso (Organization)");
            await webView.WaitUntilAsync(
                $"document.querySelector('{Page} #datetablename .listener').value === 'Date'");
            Assert.Equal("Standard", await webView.ReadDateOptionAsync("configurationindex"));
        });
    }

    /// <summary>
    /// In Bravo 1.x, the options of a template from "(Browse...)" stayed hidden until the user applied it.
    /// </summary>
    [Fact]
    public Task Pick_ShowsOptionsOfTemplate()
    {
        return RunOnManageDatesAsync(async webView =>
        {
            await webView.ChangeDateOptionAsync("configurationindex", "-1");
            await _filePicker.Opened.WaitAsync(TimeSpan.FromSeconds(10), TestContext.Current.CancellationToken);
            // Until the user has picked a file, the list shows the earlier choice.
            await webView.WaitUntilAsync(
                $"document.querySelector('{Page} #configurationindex .listener').value === '0'");

            _filePicker.Close(SampleDateTemplate.SavePackage(
                _folder.Path,
                "Weekly",
                "Config-07",
                configuration => configuration["Name"] = "R&D <b>dates</b>"));

            await WaitForTemplatesAsync(
                webView,
                "Standard",
                "Contoso (Organization)",
                "R&D <b>dates</b>",
                "(Browse...)");
            Assert.Equal("R&D <b>dates</b>", await webView.ReadDateOptionAsync("configurationindex"));
            Assert.Equal("4-4-5", await webView.ReadDateOptionAsync("defaults-quarterweektype"));
            await webView.WaitForElementAsync($"{Page} .sample-data [tabulator-field=\"Fiscal Week\"]");
            Assert.Empty(UserTemplates.Read());

            await webView.OpenDatesPreviewAsync();
            await webView.ClickAsync(ApplyButton);
            await Wait.UntilAsync(() => _engineClient.TomDatabase.Model.ExtendedProperties.Count == 1);
        });
    }

    /// <summary>
    /// The user first tries the template on the page, and then adds it to the list.
    /// </summary>
    [Fact]
    public Task Add_UpdatesTemplateThatUserHasPicked()
    {
        _filePicker.Close(SampleDateTemplate.SavePackage(_folder.Path, "Sales"));

        return RunOnManageDatesAsync(async webView =>
        {
            await webView.ChangeDateOptionAsync("configurationindex", "-1");
            await WaitForTemplatesAsync(webView, "Standard", "Contoso (Organization)", "Sales", "(Browse...)");

            await webView.ClickAsync($"{Page} .manage-templates");
            await WaitForRowsAsync(webView, "Contoso|Organization");
            await webView.ClickAsync($"{Tab} .browse-templates");

            await WaitForTemplatesAsync(webView, "Standard", "Contoso (Organization)", "Sales (User)", "(Browse...)");
            Assert.Equal("Sales (User)", await webView.ReadDateOptionAsync("configurationindex"));
        });
    }

    /// <summary>
    /// The names inside a template can come from somebody else too.
    /// </summary>
    [Fact]
    public Task Names_AreShownAsText()
    {
        const string ColumnName = "<b>Anno</b> Trimestre";
        const string TableName = "<b>\"Dates\"</b>";
        var path = SampleDateTemplate.SavePackage(_folder.Path, "Names");
        // The report is in Italian.
        File.WriteAllText(path, File.ReadAllText(path).Replace("\"Anno Trimestre\"", $"\"{ColumnName}\""));
        _filePicker.Close(path);
        PrepareReport("Contoso");
        _engineClient.TomDatabase.Model.Tables["Date"].Name = TableName;

        return RunOnManageDatesAsync(
            async webView =>
            {
                Assert.Equal(TableName, await webView.ReadDateOptionAsync("datetablename"));
                await webView.ChangeDateOptionAsync("configurationindex", "-1");
                await WaitForTemplatesAsync(webView, "Contoso (Current)", "Standard", "Names", "(Browse...)");

                await WaitForColumnAsync(webView, $"{Page} .sample-data", ColumnName);

                await webView.OpenDatesPreviewAsync();
                var tableRow = FindRow($"{PreviewPage} .columns-browser", TableName);
                await webView.ExecuteScriptAsync($"{tableRow}.click()");
                await WaitForColumnAsync(webView, $"{PreviewPage} .table-preview", ColumnName);
            },
            HasDateTables);
    }

    [Fact]
    public Task MovedTemplate_IsFoundByName()
    {
        PrepareReport("Contoso");

        return RunOnManageDatesAsync(
            async webView =>
            {
                // The template of the organization isn't there a second time.
                Assert.Equal(["Contoso (Current)", "Standard", "(Browse...)"], await ReadTemplatesAsync(webView));
                Assert.False(await webView.ExistsAsync($"{PreviewButton}[disabled]"));
            },
            HasDateTables);
    }

    [Fact]
    public Task MissingTemplate_TellsUserWhatToDo()
    {
        PrepareReport("R&D <b>dates</b>");
        _filePicker.Close(SampleDateTemplate.SavePackage(
            _folder.Path,
            "Weekly",
            "Config-07",
            configuration => configuration["Name"] = "R&D <b>dates</b>"));

        return RunOnManageDatesAsync(
            async webView =>
            {
                Assert.Contains(
                    "open the Templates tab",
                    await webView.WaitForModelCheckAsync("Bravo cannot find the date"));
                Assert.Contains("R&D <b>dates</b>", await webView.WaitForModelCheckAsync("Bravo cannot find"));
                Assert.Equal("R&D <b>dates</b> (Current)", await webView.ReadDateOptionAsync("configurationindex"));
                Assert.True(await webView.ExistsAsync($"{PreviewButton}[disabled]"));

                await webView.ClickAsync($"{Page} .manage-templates");
                await WaitForRowsAsync(webView, "Contoso|Organization");
                await webView.ClickAsync($"{Tab} .browse-templates");

                await webView.WaitForModelCheckAsync(HasDateTables);
                Assert.False(await webView.ExistsAsync($"{PreviewButton}[disabled]"));
                Assert.Equal(
                    ["R&D <b>dates</b> (Current)", "Standard", "Contoso (Organization)", "(Browse...)"],
                    await ReadTemplatesAsync(webView));
            },
            "The current settings cannot be applied.");
    }

    [Fact]
    public async Task SlowTemplate_DoesNotHoldUpOthers()
    {
        const string Notice = "Some templates are still loading";
        using var slowFile = new SlowFile(".package.json");
        AddTemplate(slowFile.Path, "Slow");
        AddTemplate(SampleDateTemplate.SavePackage(_folder.Path, "Sales"), "Sales");

        await RunOnManageDatesAsync(async webView =>
        {
            Assert.Equal(
                ["Standard", "Contoso (Organization)", "Sales (User)", "(Browse...)"],
                await ReadTemplatesAsync(webView));
            Assert.Contains(Notice, await webView.ReadTextAsync($"{Page} .templates-notice"));
            await webView.ChangeDateOptionAsync("datetablename", "Calendar");

            slowFile.Dispose();

            await webView.WaitUntilAsync($"document.querySelector('{Page} .templates-notice').hidden");
            Assert.Equal("Calendar", await webView.ReadDateOptionAsync("datetablename"));
        });
    }

    [Fact]
    public Task OrganizationFolder_ShowsWhyItCannotBeRead()
    {
        Directory.Delete(_organizationFolder, recursive: true);

        return RunOnManageDatesAsync(async webView =>
        {
            const string Reason = "Bravo cannot read the folder that contains your organization's date templates.";
            Assert.Equal(["Standard", "(Browse...)"], await ReadTemplatesAsync(webView));
            Assert.Contains(Reason, await webView.ReadTextAsync($"{Page} .templates-notice"));

            await webView.ClickAsync($"{Page} .manage-templates");

            await webView.WaitUntilAsync($"document.querySelector('{Tab} .templates-notice')?.hidden === false");
            Assert.Contains(Reason, await webView.ReadTextAsync($"{Tab} .templates-notice"));
        });
    }

    private static Task ClickActionAsync(WebViewControl webView, string name, string action)
    {
        return webView.ExecuteScriptAsync($"{FindTabRow(name)}.querySelector('.{action}').click()");
    }

    private static Task EnterNameAsync(WebViewControl webView, string name)
    {
        return webView.ExecuteScriptAsync(
            $"{{ const input = document.querySelector('{CreateDialog} .template-name'); "
                + $"input.value = {JsonSerializer.Serialize(name)}; input.dispatchEvent(new Event('keyup')); }}");
    }

    private static string FindTabRow(string name)
    {
        return $"[...document.querySelectorAll('{Tab} .tabulator-row')].find(row => "
            + $"row.querySelector('[tabulator-field=name]').innerText.trim() === {JsonSerializer.Serialize(name)})";
    }

    private static async Task OpenTabAsync(WebViewControl webView)
    {
        await webView.ClickAsync("#ctrl-options");
        await webView.ClickAsync("#item-dev");
        await webView.WaitForElementAsync($"{Tab} .tabulator-row");
    }

    private static Task<string?> ReadActionsAsync(WebViewControl webView, string name)
    {
        return webView.EvaluateAsync(
            $"[...{FindTabRow(name)}.querySelectorAll('.actions-ctrl span')].map(span => span.classList[0]).join('|')");
    }

    private static async Task<string[]> ReadRowsAsync(WebViewControl webView)
    {
        var json = await webView.ExecuteScriptAsync(
            $"[...document.querySelectorAll('{Tab} .tabulator-row')].map(row => "
                + "['name', 'type'].map(field => "
                + "row.querySelector(`[tabulator-field=${field}]`).innerText.trim()).join('|'))");

        return JsonSerializer.Deserialize<string[]>(json)!;
    }

    /// <summary>
    /// Returns the names in the list of templates, without the ones of Bravo after the first.
    /// </summary>
    private static async Task<string[]> ReadTemplatesAsync(WebViewControl webView)
    {
        var json = await webView.ExecuteScriptAsync(
            $"[...document.querySelectorAll('{Page} #configurationindex option')].map(option => option.text)");
        string[] otherTemplates =
            ["Standard - Fiscal", "Monthly", "Monthly - Fiscal", "Custom", "Custom - Fiscal", "Weekly"];

        return [.. JsonSerializer.Deserialize<string[]>(json)!.Except(otherTemplates)];
    }

    private static Task<string?> ReadTooltipAsync(WebViewControl webView, string name)
    {
        return webView.EvaluateAsync($"{FindTabRow(name)}.querySelector('[tabulator-field=name] span').title");
    }

    private static Task WaitForColumnAsync(WebViewControl webView, string table, string name)
    {
        return webView.WaitUntilAsync(
            $"[...document.querySelectorAll('{table} .tabulator-col-title')]"
                + $".some(title => title.textContent === {JsonSerializer.Serialize(name)})");
    }

    private static Task WaitForRowsAsync(WebViewControl webView, params string[] rows)
    {
        return Wait.UntilAsync(
            async () => (await ReadRowsAsync(webView)).SequenceEqual(rows),
            $"the tab shows {string.Join(", ", rows)}");
    }

    private static Task WaitForTemplatesAsync(WebViewControl webView, params string[] names)
    {
        return Wait.UntilAsync(
            async () => (await ReadTemplatesAsync(webView)).SequenceEqual(names),
            $"the page shows {string.Join(", ", names)}");
    }

    private void AddTemplate(string path, string name)
    {
        UserTemplates.Add(new UserDateTemplateEntry { Path = path, Name = name });
    }

    /// <summary>
    /// Adds date tables to the report, as if somebody else had created them with a template of their own.
    /// </summary>
    private void PrepareReport(string templateName)
    {
        var model = _engineClient.TomDatabase.Model;
        SampleDateModel.ApplyTo(model);
        SampleDateModel.SetOption(model, "isCustom", true);
        SampleDateModel.SetOption(model, "name", templateName);
        SampleDateModel.SetOption(model, "templateUri", "file:///C:/Users/author/dist/Template.package.json");
    }

    private Task RunOnManageDatesAsync(Func<WebViewControl, Task> test, string modelCheck = Compatible)
    {
        return _fixture.RunOnHomePageAsync(async webView =>
        {
            await webView.OpenManageDatesAsync("Sales");
            await webView.WaitForModelCheckAsync(modelCheck);
            await test(webView);
        });
    }
}
