using System;
using System.IO;
using System.Linq;
using System.Net.Http;
using System.Security;
using System.Threading.Tasks;
using Bravo.Core;
using Bravo.Core.Policies;
using Bravo.Core.PowerBI.Service;
using Bravo.Tests.Shared;
using Bravo.Tests.Shell;
using Bravo.Tests.WebView;
using Bravo.WebView;
using Xunit;

namespace Bravo.Tests.PowerBI.Service;

public sealed class SignInDialogTests : IAsyncLifetime
{
    private const string Dialog = SignInDialogExtensions.Dialog;
    private const string Email = "user@contoso.com";
    private const string SignInButton = SignInDialogExtensions.SignInButton;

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
    public Task SignIn_ShowsAccountUntilUserSignsOut() => _fixture.RunOnHomePageAsync(async webView =>
    {
        const string Picture = "document.querySelector('#ctrl-user').src";

        await webView.SignInAsync(Email);

        await webView.WaitForTooltipOfAccountAsync("Signed in as Contoso User");
        await webView.WaitUntilAsync($"{Picture}.startsWith('data:image/gif;base64,')");
        await webView.ClickAsync("#ctrl-options");
        await webView.WaitForElementAsync("#dialog-options .signout");
        Assert.Contains("Signed in as Contoso User", await webView.ReadTextAsync("#dialog-options"));

        await webView.ClickAsync("#dialog-options .signout");

        await webView.WaitForElementAsync("#dialog-options .signin");
        await webView.WaitForTooltipOfAccountAsync("Sign In");
        Assert.EndsWith("/images/user.svg", await webView.EvaluateAsync(Picture));
    });

    [Fact]
    public Task SignIn_SignsInFromOptions() => _fixture.RunOnHomePageAsync(async webView =>
    {
        await webView.ClickAsync("#ctrl-options");
        await webView.WaitForElementAsync("#dialog-options .signin");

        await webView.ClickAsync("#dialog-options .signin");
        await webView.WaitForElementAsync(Dialog);
        await webView.TypeEmailAsync(Email);
        await webView.ClickSignInAsync();

        await webView.WaitForElementAsync("#dialog-options .signout");
    });

    [Fact]
    public Task Show_RestoresAccountAfterReload() => _fixture.RunOnHomePageAsync(async webView =>
    {
        await webView.SignInAsync(Email);

        await webView.NavigateAsync(webView.Reload);

        await webView.WaitForTooltipOfAccountAsync("Signed in as Contoso User");
        Assert.Single(_authenticator.Requests);
    });

    [Fact]
    public Task Show_AsksNothingAndFillsAccountThatCannotBeRenewed() => UIThread.RunAsync(async () =>
    {
        _handler.Clouds = ["GlobalCloud", "ChinaCloud"];
        _authenticator.SilentError = ServiceErrors.SignInRequired;
        SaveAccount(cloudName: "ChinaCloud");
        using var window = _fixture.CreateWindow();
        var webView = await window.ShowHomePageAsync();
        await WaitForAccountAsync(webView);

        Assert.Single(_authenticator.SilentRequests);
        Assert.False(await webView.ExistsAsync(Dialog));
        await webView.ShowSignInDialogAsync();

        Assert.Equal(Email, await webView.EvaluateAsync($"document.querySelector('{Dialog} .signin-email').value"));
        Assert.Equal("ChinaCloud", await webView.EvaluateAsync("document.querySelector('.signin-env').value"));
        await webView.ClickSignInAsync();
        await webView.WaitForTooltipOfAccountAsync("Signed in as Contoso User");
        var request = Assert.Single(_authenticator.Requests);
        Assert.Equal((Email, "ChinaCloud"), (request.Email, request.Cloud.Name));
    });

    [Fact]
    public Task TypeEmail_LetsUserChooseCloud() => _fixture.RunOnHomePageAsync(async webView =>
    {
        const string Clouds = "[...document.querySelectorAll('.signin-env option')].map(o => o.innerText).join('|')";
        _handler.Clouds = ["GlobalCloud", "USGovCloud"];
        await webView.ShowSignInDialogAsync();

        await webView.TypeEmailAsync(Email);
        Assert.True(await webView.ExistsAsync($"{SignInButton}[disabled]"));
        await webView.WaitForElementAsync(".signin-env");

        Assert.Equal("Power BI|Power BI for US Government", await webView.EvaluateAsync(Clouds));
        await webView.ExecuteScriptAsync("""
            {
                const select = document.querySelector('.signin-env');
                select.value = 'USGovCloud';
                select.dispatchEvent(new Event('change'));
            }
            """);
        await webView.ClickSignInAsync();
        await webView.WaitForRemovalAsync(Dialog);
        Assert.Equal("USGovCloud", Assert.Single(_authenticator.Requests).Cloud.Name);
    });

    [Fact]
    public Task TypeEmail_IgnoresLateAnswerForEarlierAddress() => _fixture.RunOnHomePageAsync(async webView =>
    {
        _handler.CloudsOfAccounts["slow@contoso.com"] = ["ChinaCloud"];
        _handler.SlowAccounts["slow@contoso.com"] = true;
        await webView.ShowSignInDialogAsync();
        await webView.TypeEmailAsync("slow@contoso.com");
        await Wait.UntilAsync(() => _handler.Requests.Count == 1);

        await webView.TypeEmailAsync(Email);
        _handler.SlowAccounts.Clear();
        await webView.ClickSignInAsync();

        await webView.WaitForRemovalAsync(Dialog);
        var request = Assert.Single(_authenticator.Requests);
        Assert.Equal((Email, "GlobalCloud"), (request.Email, request.Cloud.Name));
    });

    [Fact]
    public Task TypeEmail_StopsCheckWhenAddressIsCleared() => _fixture.RunOnHomePageAsync(async webView =>
    {
        await webView.ShowSignInDialogAsync();
        await webView.TypeEmailAsync(Email);

        await webView.TypeEmailAsync("");

        Assert.True(await webView.ExistsAsync($"{SignInButton}[disabled]"));
        // The check of the first address would come before this one.
        await webView.TypeEmailAsync("other@contoso.com");
        await webView.WaitForSignInButtonAsync();
        Assert.Contains("other%40contoso.com", Assert.Single(_handler.Requests).Address.Query);
    });

    [Fact]
    public Task TypeEmail_RefusesUnknownAccount() => _fixture.RunOnHomePageAsync(async webView =>
    {
        await webView.ShowSignInDialogAsync();

        await webView.TypeEmailAsync("unknown@contoso.com");

        Assert.Equal("Please enter a valid Power BI account.", await ReadErrorAsync(webView));
        Assert.True(await webView.ExistsAsync($"{SignInButton}[disabled]"));
    });

    [Theory]
    [InlineData(false, "Bravo cannot read the Power BI discovery address")]
    [InlineData(true, "The Power BI discovery address set on this computer is not valid.")]
    public Task TypeEmail_ExplainsWrongDiscoveryAddress(bool isRead, string message) => UIThread.RunAsync(async () =>
    {
        var addressError = isRead
            ? PolicyErrors.InvalidDiscoveryAddress("HKEY_LOCAL_MACHINE", "api.powerbigov.us")
            : PolicyErrors.DiscoveryAddressReadFailed("HKEY_LOCAL_MACHINE", new SecurityException("Access denied"));
        var policies = new ApplicationPolicies
        {
            PowerBIDiscoveryAddress = addressError,
        };
        await using var fixture = await MainFormFixture.StartAsync(
            new FakePolicyReader(policies),
            serviceHandler: _handler);
        using var window = fixture.CreateWindow();
        var webView = await window.ShowHomePageAsync();
        await webView.ShowSignInDialogAsync();

        await webView.TypeEmailAsync(Email);

        var error = await ReadErrorAsync(webView);
        Assert.StartsWith(message, error);
        Assert.All(addressError.Detail!.Split('\n'), line => Assert.Contains(line, error));
        Assert.Empty(_handler.Requests);
    });

    [Fact]
    public Task SignIn_TriesFailedCheckAgain() => _fixture.RunOnHomePageAsync(async webView =>
    {
        _handler.Discovery = () => throw new HttpRequestException(HttpRequestError.NameResolutionError);
        await webView.ShowSignInDialogAsync();
        await webView.TypeEmailAsync(Email);
        Assert.StartsWith("Bravo cannot connect to the Power BI service.", await ReadErrorAsync(webView));

        _handler.Discovery = null;
        await webView.ClickSignInAsync();

        await webView.WaitForTooltipOfAccountAsync("Signed in as Contoso User");
    });

    [Fact]
    public Task SignIn_ShowsReasonAndLetsUserTryAgain() => _fixture.RunOnHomePageAsync(async webView =>
    {
        const string Reason = "AADSTS50105: <b>Power BI Desktop</b> is blocked.";
        _authenticator.Error = ServiceErrors.SignInFailed(new InvalidOperationException(Reason));
        await webView.ShowSignInDialogAsync();
        await webView.TypeEmailAsync(Email);
        await webView.ClickSignInAsync();

        var error = await ReadErrorAsync(webView);

        Assert.StartsWith("The sign-in could not be completed.", error);
        Assert.Contains(Reason, error);
        Assert.Contains("Copy Error", error);
        _authenticator.Error = null;
        await webView.ClickSignInAsync();
        await webView.WaitForTooltipOfAccountAsync("Signed in as Contoso User");
    });

    [Fact]
    public Task SignIn_CopiesErrorWithoutNamingUserAndOrganization() => _fixture.RunOnHomePageAsync(async webView =>
    {
        const string Reason = "AADSTS50020: User account 'user@contoso.com' does not exist in tenant 'Contoso Ltd'.";
        // The library adds Microsoft's answer to the text of its exceptions.
        var response = $$"""{ "error_description": "{{Reason.Replace("'", @"\u0027")}}" }""";
        _authenticator.Error = ServiceErrors.SignInFailed(
            new InvalidOperationException(Reason, new InvalidOperationException(response)));
        await webView.ShowSignInDialogAsync();
        await webView.TypeEmailAsync(Email);
        await webView.ClickSignInAsync();
        Assert.Contains(Reason, await ReadErrorAsync(webView));
        // A page can use the clipboard only while it has the focus, which a test window may not have.
        await webView.ExecuteScriptAsync(
            "navigator.clipboard.writeText = async text => { window.copiedText = text; };");

        await webView.ClickAsync($"{Dialog} .copy-error");

        var text = await webView.EvaluateAsync("window.copiedText");
        Assert.Contains("AADSTS50020: User account 'xxx' does not exist in tenant 'xxx'.", text);
        Assert.Contains(@"does not exist in tenant \u0027xxx\u0027.", text);
        Assert.DoesNotContain("contoso", text, StringComparison.OrdinalIgnoreCase);
    });

    [Fact]
    public Task SignIn_ShowsNothingWhenUserCancelsInWindow() => _fixture.RunOnHomePageAsync(async webView =>
    {
        _authenticator.Error = ServiceErrors.SignInCanceled;
        await webView.ShowSignInDialogAsync();
        await webView.TypeEmailAsync(Email);
        await webView.ClickSignInAsync();
        await Wait.UntilAsync(() => _authenticator.Requests.Count == 1);

        await webView.WaitForSignInButtonAsync();

        Assert.Equal("", await webView.ReadTextAsync($"{Dialog} .env-list"));
    });

    [Fact]
    public Task Close_EndsSignIn() => _fixture.RunOnHomePageAsync(async webView =>
    {
        _authenticator.IsWindowOpen = true;
        await webView.ShowSignInDialogAsync();
        await webView.TypeEmailAsync(Email);
        await webView.ClickSignInAsync();
        await Wait.UntilAsync(() => _authenticator.Requests.Count == 1);

        await webView.ClickAsync($"{Dialog} .ctrl-close");

        await Wait.UntilAsync(() => !_authenticator.IsWindowOpen);
        // The next one can start at once.
        await webView.SignInAsync(Email);
        await webView.WaitForTooltipOfAccountAsync("Signed in as Contoso User");
    });

    [Fact]
    public Task Show_OpensOnlyOneDialog() => _fixture.RunOnHomePageAsync(async webView =>
    {
        await webView.ClickAsync("#ctrl-user");
        await webView.ClickAsync("#ctrl-user");
        await webView.WaitForElementAsync(Dialog);
        await webView.ClickAsync("#ctrl-user");

        Assert.Equal("1", await webView.ExecuteScriptAsync($"document.querySelectorAll('{Dialog}').length"));
    });

    [Fact]
    public Task Show_RestoresAccountAfterOfflineStart() => UIThread.RunAsync(async () =>
    {
        _authenticator.SilentError = ServiceErrors.NotConnected(new HttpRequestException());
        SaveAccount(cloudName: "GlobalCloud");
        using var window = _fixture.CreateWindow();
        var webView = await window.ShowHomePageAsync();
        await WaitForAccountAsync(webView);

        _authenticator.SilentError = null;
        await webView.ClickAsync("#ctrl-user");

        await webView.WaitForTooltipOfAccountAsync("Signed in as Contoso User");
        Assert.False(await webView.ExistsAsync(Dialog));
        Assert.Empty(_authenticator.Requests);
    });

    [Fact]
    public Task Call_AsksToSignInAndContinues() => _fixture.RunOnHomePageAsync(async webView =>
    {
        await webView.SignInAsync(Email);
        await webView.WaitUntilAsync("document.querySelector('#ctrl-user').classList.contains('photo')");
        _authenticator.SilentError = ServiceErrors.SignInRequired;
        // Until Bravo lists the datasets, stand in for that route. The first call finds out that the sign-in has
        // expired, as the photo's route does.
        await webView.ExecuteScriptAsync("""
            {
                const fetch = window.fetch;
                window.datasetCalls = 0;
                window.fetch = async (address, options) => {
                    if (!address.endsWith('/ListDatasets')) return fetch(address, options);

                    const isFirst = ++window.datasetCalls == 1;
                    if (isFirst) await fetch('/api/power-bi/service/account/photo', options);
                    const type = 'https://docs.sqlbi.com/bravo/problems/power-bi/service/sign-in-required';
                    return new Response(JSON.stringify(isFirst ? { type } : []), {
                        status: isFirst ? 400 : 200,
                        headers: { 'Content-Type': `application/${isFirst ? 'problem+' : ''}json; charset=utf-8` }
                    });
                };
            }
            """);

        await webView.ClickAsync(".quick-attach-pbi");
        await webView.WaitForElementAsync("#item-connect-pbi");
        await webView.ClickAsync("#item-connect-pbi");

        await webView.WaitForElementAsync(Dialog);
        await webView.WaitForTooltipOfAccountAsync("Sign In");
        _authenticator.SilentError = null;
        await webView.ClickSignInAsync();
        await webView.WaitForTooltipOfAccountAsync("Signed in as Contoso User");
        await webView.WaitUntilAsync("window.datasetCalls === 2");
        Assert.Equal(2, _authenticator.Requests.Count);
    });

    [Fact]
    public Task SignIn_ShowsNameAsText() => _fixture.RunOnHomePageAsync(async webView =>
    {
        _authenticator.Name = "Contoso <img src='x' class='injected'>User";
        await webView.SignInAsync(Email);

        await webView.ClickAsync("#ctrl-user");
        Assert.Contains("Contoso User", await webView.ReadTextAsync(".contextualMenu"));

        await webView.ClickAsync("#ctrl-options");
        await webView.WaitForElementAsync("#dialog-options .signout");
        Assert.Contains("Contoso User", await webView.ReadTextAsync("#dialog-options"));
        Assert.False(await webView.ExistsAsync(".injected"));
    });

    private static async Task<string?> ReadErrorAsync(WebViewControl webView)
    {
        await webView.WaitForElementAsync($"{Dialog} .status .message");

        return await webView.ReadTextAsync($"{Dialog} .status");
    }

    /// <summary>
    /// Waits until the page knows whether the user is signed in, which it asks the host at startup.
    /// </summary>
    private static Task WaitForAccountAsync(WebViewControl webView)
    {
        const string Responses =
            "performance.getEntriesByName(location.origin + '/api/power-bi/service/account')";

        return webView.WaitUntilAsync($"{Responses}.some(entry => entry.responseEnd > 0)");
    }

    /// <summary>
    /// Leaves an account in the host's data folder, as an earlier run of Bravo does.
    /// </summary>
    private void SaveAccount(string cloudName)
    {
        var clouds = _handler.Clouds.Select(FakeServiceHandler.CreateCloud).ToArray();
        var account = new ServiceAccount
        {
            Email = Email,
            Name = "Contoso User",
            Cloud = clouds.Single(cloud => cloud.Name == cloudName),
            Clouds = clouds,
            UseSystemBrowser = false,
            TokenCache = [],
        };
        var dataFolder = new DataFolder(Path.GetDirectoryName(_fixture.SettingsPath)!);

        Assert.True(new ServiceAccountFile(dataFolder, new NullServiceAccountProtector()).Save(account).IsSuccess);
    }
}
