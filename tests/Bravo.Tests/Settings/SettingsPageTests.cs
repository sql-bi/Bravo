using System;
using System.Drawing;
using System.IO;
using System.Linq;
using System.Text.Json.Nodes;
using System.Threading.Tasks;
using Bravo.Shell;
using Bravo.Tests.Shell;
using Bravo.Tests.WebView;
using Bravo.WebView;
using Xunit;

namespace Bravo.Tests.Settings;

public sealed class SettingsPageTests(MainFormFixture fixture) : IClassFixture<MainFormFixture>, IDisposable
{
    private const string HasErrorDialog = "document.querySelector('#dialog-error') !== null";

    private readonly MainFormFixture _fixture = fixture;

    public void Dispose()
    {
        if (File.Exists(_fixture.SettingsPath))
        {
            File.SetAttributes(_fixture.SettingsPath, FileAttributes.Normal);
            File.Delete(_fixture.SettingsPath);
        }
    }

    [Theory]
    [InlineData(1, "#F3F3F3", false)]
    [InlineData(2, "#202020", true)]
    public Task Show_StartsInSavedTheme(int theme, string backColor, bool isDark) => UIThread.RunAsync(async () =>
    {
        WriteSettings($$"""{ "theme": {{theme}} }""");
        using var window = _fixture.CreateWindow();
        var webView = await window.ShowPageAsync();
        // Block the page's API calls to check what it draws while it waits for a response.
        await webView.CoreWebView2.AddScriptToExecuteOnDocumentCreatedAsync(
            "window.fetch = () => new Promise(() => {});");

        await webView.NavigateAsync(webView.Reload);

        var splashScreen = window.Controls.OfType<SplashScreen>().Single();
        Assert.Equal(ColorTranslator.FromHtml(backColor), splashScreen.BackColor);
        Assert.Equal(isDark ? "dark" : "", await webView.EvaluateAsync("document.body.className"));
        Assert.Equal("", await webView.EvaluateAsync("document.querySelector('.root').innerHTML"));
    });

    [Fact]
    public Task Show_UsesSavedLanguage() => UIThread.RunAsync(async () =>
    {
        // Bravo 1.x saves the Windows culture if the user never chooses a language.
        WriteSettings("""{ "customOptions": { "locale": "it-IT" } }""");
        using var window = _fixture.CreateWindow();

        var webView = await ShowHomePageAsync(window);

        Assert.Equal("Opzioni", await webView.EvaluateAsync("document.querySelector('#ctrl-options').title"));
    });

    [Fact]
    public Task Show_DoesNotSaveSettings() => UIThread.RunAsync(async () =>
    {
        using var window = _fixture.CreateWindow();

        await ShowHomePageAsync(window);
        await GiveTimeToSaveAsync();

        Assert.False(File.Exists(_fixture.SettingsPath));
    });

    [Theory]
    [InlineData("""{ "theme": "dark" }""", "These settings aren't valid: theme.")]
    [InlineData("This isn't JSON.", "invalid")]
    public Task Show_TellsUserThatDefaultsAreUsed(string content, string details) => UIThread.RunAsync(async () =>
    {
        WriteSettings(content);
        using var window = _fixture.CreateWindow();

        var webView = await ShowHomePageAsync(window);

        await webView.WaitUntilAsync(HasErrorDialog);
        var text = await webView.EvaluateAsync("document.querySelector('#dialog-error').innerText");
        Assert.Contains("usersettings.backup.json", text);
        Assert.Contains(details, text);
    });

    [Fact]
    public Task Show_KeepsSettingsThatCouldNotBeRead() => UIThread.RunAsync(async () =>
    {
        const string Settings = """{ "theme": 2 }""";
        WriteSettings(Settings);
        using var window = _fixture.CreateWindow();
        var stream = File.Open(_fixture.SettingsPath, FileMode.Open, FileAccess.ReadWrite, FileShare.None);
        var webView = await ShowHomePageAsync(window);
        await webView.WaitUntilAsync(HasErrorDialog);
        await stream.DisposeAsync();

        await ClickAsync(webView, "#ctrl-theme");
        await GiveTimeToSaveAsync();

        Assert.Equal(Settings, File.ReadAllText(_fixture.SettingsPath));
    });

    [Fact]
    public Task ChangeTheme_SavesItWithOtherSettings() => UIThread.RunAsync(async () =>
    {
        WriteSettings("""{ "updateCheckEnabled": false, "theme": 2, "customOptions": { "locale": "it" } }""");
        using var window = _fixture.CreateWindow();
        var webView = await ShowHomePageAsync(window);

        // Switches from the dark theme to the Windows theme.
        await ClickAsync(webView, "#ctrl-theme");
        await WaitForSaveAsync(webView);

        var settings = JsonNode.Parse(File.ReadAllText(_fixture.SettingsPath))!;
        Assert.Equal(0, (int?)settings["theme"]);
        Assert.False((bool?)settings["updateCheckEnabled"]);
        Assert.Equal("it", (string?)settings["customOptions"]?["locale"]);
    });

    [Fact]
    public Task ChangeTheme_TellsUserOnceThatItCannotBeSaved() => UIThread.RunAsync(async () =>
    {
        WriteSettings("{}");
        File.SetAttributes(_fixture.SettingsPath, FileAttributes.ReadOnly);
        using var window = _fixture.CreateWindow();
        var webView = await ShowHomePageAsync(window);

        await ClickAsync(webView, "#ctrl-theme");
        await webView.WaitUntilAsync(HasErrorDialog);
        await ClickAsync(webView, "#ctrl-theme");
        await GiveTimeToSaveAsync();

        Assert.Equal("1", await webView.ExecuteScriptAsync("document.querySelectorAll('#dialog-error').length"));
        Assert.Contains(
            "Unable to save the settings.",
            await webView.EvaluateAsync("document.querySelector('#dialog-error').innerText"));
    });

    [Fact]
    public Task OpenTemplates_KeepsTemplatesOfUser() => UIThread.RunAsync(async () =>
    {
        WriteSettings("""{ "customOptions": { "templates": [{ "name": "Fiscal calendar", "type": 0 }] } }""");
        using var window = _fixture.CreateWindow();
        var webView = await ShowHomePageAsync(window);

        await ClickAsync(webView, "#ctrl-options");
        await ClickAsync(webView, "#item-dev");
        await webView.WaitUntilAsync("document.querySelector('.templates-table .tabulator-row') !== null");
        await WaitForSaveAsync(webView);

        var settings = JsonNode.Parse(File.ReadAllText(_fixture.SettingsPath))!;
        var templates = settings["customOptions"]!["templates"]!.AsArray();
        Assert.Equal("Fiscal calendar", (string?)Assert.Single(templates)?["name"]);
    });

    private static Task ClickAsync(WebViewControl webView, string selector)
    {
        return webView.ExecuteScriptAsync($"document.querySelector('{selector}').click()");
    }

    private static async Task<WebViewControl> ShowHomePageAsync(MainForm window)
    {
        var webView = await window.ShowPageAsync();
        await webView.WaitUntilAsync("document.querySelector('.welcome') !== null");

        return webView;
    }

    /// <summary>
    /// Gives the page time for a save that shouldn't happen, or that should fail.
    /// </summary>
    private static Task GiveTimeToSaveAsync()
    {
        return Task.Delay(TimeSpan.FromMilliseconds(500), TestContext.Current.CancellationToken);
    }

    private static Task WaitForSaveAsync(WebViewControl webView)
    {
        // The page reads the settings once, so the second completed request is the save.
        return webView.WaitUntilAsync(
            "performance.getEntriesByType('resource').filter(e => e.name.endsWith('/api/settings')).length > 1");
    }

    private void WriteSettings(string content)
    {
        File.WriteAllText(_fixture.SettingsPath, content);
    }
}
