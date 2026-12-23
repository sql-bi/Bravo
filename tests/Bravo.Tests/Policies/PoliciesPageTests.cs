using System.Linq;
using System.Security;
using System.Threading.Tasks;
using Bravo.Core.Policies;
using Bravo.Core.Settings;
using Bravo.Tests.Settings;
using Bravo.Tests.Shared;
using Bravo.Tests.Shell;
using Bravo.Tests.WebView;
using Bravo.WebView;
using Xunit;

namespace Bravo.Tests.Policies;

public sealed class PoliciesPageTests
{
    private const string NoticeCount = "document.querySelectorAll('.policy-notice').length";

    // The tab of each option in Options, and its control.
    private static readonly (string Tab, string Control)[] s_options =
    [
        ("#item-general", "#usesystembrowserforauthentication .listener"),
        ("#item-telemetry", "#telemetryenabled .listener"),
        ("#item-dev", "#customtemplatesenabled .listener"),
        ("#item-about", ".auto-check-option input"),
    ];

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public Task ShowOptions_LocksOptionsAtValuesOfPolicies(bool policy) => UIThread.RunAsync(async () =>
    {
        await using var fixture = await MainFormFixture.StartAsync(FakePolicyReader.WithAllPolicies(policy));
        WriteChoices(fixture, !policy);
        using var window = fixture.CreateWindow();
        var webView = await window.ShowHomePageAsync();

        await ShowOptionsAsync(webView);

        foreach (var (_, control) in s_options)
        {
            Assert.Equal(policy, await HasStateAsync(webView, control, "checked"));
            Assert.True(await HasStateAsync(webView, control, "disabled"), control);
        }

        Assert.Equal($"{s_options.Length}", await webView.ExecuteScriptAsync(NoticeCount));
    });

    [Fact]
    public Task ShowOptions_LetsUserChangeOptionsWithoutPolicies() => UIThread.RunAsync(async () =>
    {
        await using var fixture = await MainFormFixture.StartAsync(new NullPolicyReader());
        WriteChoices(fixture, true);
        using var window = fixture.CreateWindow();
        var webView = await window.ShowHomePageAsync();

        await ShowOptionsAsync(webView);

        Assert.Equal("0", await webView.ExecuteScriptAsync(NoticeCount));
        foreach (var (_, control) in s_options)
        {
            Assert.True(await HasStateAsync(webView, control, "checked"), control);
            await webView.ClickAsync(control);
        }

        await Wait.UntilAsync(() => ReadChoices(fixture).All(choice => choice is false));
    });

    [Fact]
    public Task ChangeTheme_KeepsChoicesOfUserUnderPolicies() => UIThread.RunAsync(async () =>
    {
        await using var fixture = await MainFormFixture.StartAsync(FakePolicyReader.WithAllPolicies(false));
        WriteChoices(fixture, true);
        using var window = fixture.CreateWindow();
        var webView = await window.ShowHomePageAsync();

        await webView.ClickAsync("#ctrl-theme");
        await webView.WaitForSaveAsync();

        Assert.All(ReadChoices(fixture), choice => Assert.True(choice));
    });

    [Fact]
    public Task Show_TellsUserThatPoliciesCannotBeRead() => UIThread.RunAsync(async () =>
    {
        var error = PolicyException.ReadFailed("the registry", new SecurityException("Access is denied."));
        await using var fixture = await MainFormFixture.StartAsync(new FakePolicyReader(error));
        using var window = fixture.CreateWindow();

        var webView = await window.ShowPageAsync();

        await webView.WaitUntilAsync("document.querySelector('.error-scene') !== null");
        var text = await webView.EvaluateAsync("document.querySelector('.root').innerText");
        Assert.Contains("Bravo can't start because it can't read your organization's group policies", text);
        Assert.Contains("Access is denied.", text);
        Assert.Equal("false", await webView.ExecuteScriptAsync("document.querySelector('.welcome') !== null"));
    });

    private static async Task<bool> HasStateAsync(WebViewControl webView, string selector, string state)
    {
        return await webView.ExecuteScriptAsync($"document.querySelector('{selector}').{state}") == "true";
    }

    private static bool?[] ReadChoices(MainFormFixture fixture)
    {
        var settings = fixture.SettingsFile.Read().Settings;

        return
        [
            settings.TelemetryEnabled,
            settings.UpdateCheckEnabled,
            settings.UseSystemBrowserForAuthentication,
            settings.CustomTemplatesEnabled,
        ];
    }

    /// <summary>
    /// Opens Options and every tab that has an option with a policy. The page draws a tab when it's first opened.
    /// </summary>
    private static async Task ShowOptionsAsync(WebViewControl webView)
    {
        await webView.ClickAsync("#ctrl-options");
        foreach (var (tab, control) in s_options)
        {
            await webView.ClickAsync(tab);
            await webView.WaitUntilAsync($"document.querySelector('{control}') !== null");
        }
    }

    private static void WriteChoices(MainFormFixture fixture, bool value)
    {
        var result = fixture.SettingsFile.Save(new UserSettings
        {
            TelemetryEnabled = value,
            UpdateCheckEnabled = value,
            UseSystemBrowserForAuthentication = value,
            CustomTemplatesEnabled = value,
        });

        Assert.True(result.IsSuccess);
    }
}
