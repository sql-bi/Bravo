using System;
using System.IO;
using System.Linq;
using System.Net;
using System.Net.Http;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using Bravo.Core.Policies;
using Bravo.Core.PowerBI.Service;
using Bravo.Core.Settings;
using Bravo.Tests.Shared;
using Xunit;

namespace Bravo.Core.Tests.PowerBI.Service;

public sealed class ServiceSignInManagerTests : IDisposable
{
    private const string Cloud = "GlobalCloud";
    private const string Email = "user@contoso.com";
    private const string OtherEmail = "other@contoso.com";

    private readonly FakeServiceAuthenticator _authenticator = new();
    private readonly TemporaryFolder _folder = new();
    private readonly FakeServiceHandler _handler = new();
    private readonly HttpClient _httpClient;

    public ServiceSignInManagerTests()
    {
        _httpClient = new HttpClient(_handler);
    }

    private static CancellationToken CancellationToken => TestContext.Current.CancellationToken;

    private ServiceAccountFile AccountFile => new(new DataFolder(_folder.Path), new NullServiceAccountProtector());

    public void Dispose()
    {
        _httpClient.Dispose();
        _folder.Dispose();
    }

    [Fact]
    public async Task GetSession_ReturnsNullWithoutAccount()
    {
        var manager = CreateManager();

        Assert.Null(await manager.GetSessionAsync(CancellationToken));
        Assert.Empty(_authenticator.SilentRequests);
        Assert.Empty(_handler.Requests);
    }

    [Fact]
    public async Task SignIn_SignsInWithDiscoveredCloud()
    {
        _handler.Clouds = [Cloud, "ChinaCloud"];
        var manager = CreateManager();
        await manager.DiscoverCloudsAsync(Email, CancellationToken);

        var session = await manager.SignInAsync(Email, "ChinaCloud", CancellationToken);

        Assert.True(session.Value.IsSignedIn);
        Assert.Equal(Email, session.Value.Account.Email);
        Assert.Equal("Contoso User", session.Value.Account.Name);
        Assert.Equal("ChinaCloud", session.Value.Account.Cloud.Name);
        Assert.Equal(new Uri("https://cluster.example/"), session.Value.ClusterAddress);
        Assert.Equal("ChinaCloud", Assert.Single(_authenticator.Requests).Cloud.Name);
        // One discovery and one cluster: the sign-in doesn't ask for the clouds again.
        Assert.Equal(2, _handler.Requests.Count);
        Assert.Same(session.Value, await manager.GetSessionAsync(CancellationToken));
    }

    [Fact]
    public async Task SignIn_UsesAccountThatUserChose()
    {
        _handler.Clouds = [Cloud, "ChinaCloud"];
        _authenticator.ChosenEmail = OtherEmail;
        var manager = CreateManager();

        var session = await manager.SignInAsync(Email, Cloud, CancellationToken);

        Assert.Equal(OtherEmail, session.Value.Account.Email);
        Assert.Equal(OtherEmail, AccountFile.Read()?.Email);
        // The other cloud was found for the address that the user typed.
        Assert.Equal([Cloud], session.Value.Account.Clouds.Select(cloud => cloud.Name));
    }

    [Fact]
    public async Task SignIn_RefusesUnknownAccountAndCloud()
    {
        var manager = CreateManager();

        var unknownAccount = await manager.SignInAsync("unknown@contoso.com", Cloud, CancellationToken);
        var unknownCloud = await manager.SignInAsync(Email, "ChinaCloud", CancellationToken);

        Assert.Equal(ServiceErrors.AccountNotFound, unknownAccount.Error);
        Assert.Equal(ServiceErrors.AccountNotFound, unknownCloud.Error);
        Assert.Empty(_authenticator.Requests);
    }

    [Theory]
    [InlineData(null, false, false)]
    [InlineData(null, true, true)]
    [InlineData(false, true, false)]
    [InlineData(true, false, true)]
    public async Task SignIn_UsesBrowserIfPolicyOrSettingSaysSo(bool? policy, bool setting, bool useSystemBrowser)
    {
        var policies = new ApplicationPolicies
        {
            UseSystemBrowserForAuthentication = policy,
        };
        var manager = CreateManager(policies);
        // The setting counts from the next sign-in, without a restart.
        CreateSettingsFile().Save(new UserSettings
        {
            UseSystemBrowserForAuthentication = setting,
        });

        await manager.SignInAsync(Email, Cloud, CancellationToken);

        Assert.Equal(useSystemBrowser, Assert.Single(_authenticator.Requests).UseSystemBrowser);
        // The token is renewed in the same way.
        await GetTokenAsync(manager);
        Assert.Equal(useSystemBrowser, Assert.Single(_authenticator.SilentRequests).UseSystemBrowser);
    }

    [Fact]
    public async Task SignIn_ReplacesRememberedAccountAndItsTokens()
    {
        await SignInWithPhotoAsync(CreateManager(), Email);

        _authenticator.SilentError = ServiceErrors.SignInRequired;
        var nextManager = CreateManager();
        await nextManager.GetSessionAsync(CancellationToken);

        await nextManager.SignInAsync(OtherEmail, Cloud, CancellationToken);

        var account = AccountFile.Read();
        Assert.Equal(OtherEmail, account?.Email);
        Assert.Null(account?.Photo);
        var refreshToken = Encoding.UTF8.GetString(account!.TokenCache);
        Assert.Equal(FakeServiceAuthenticator.GetRefreshToken(OtherEmail), refreshToken);
        // The tokens of the first account weren't passed on either.
        Assert.Empty(_authenticator.Requests[^1].TokenCache);
        Assert.Equal(["powerbi-account.bin"], _folder.GetFileNames());
    }

    [Fact]
    public async Task SignIn_KeepsPhotoAndPassesTokensOfSameAccount()
    {
        var manager = CreateManager();
        await SignInWithPhotoAsync(manager, Email);

        var session = await manager.SignInAsync(Email.ToUpperInvariant(), Cloud, CancellationToken);

        Assert.NotNull(session.Value.Account.Photo);
        Assert.NotEmpty(_authenticator.Requests[^1].TokenCache);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task SignIn_KeepsPreviousSessionIfAnythingFails(bool isAuthenticationRefused)
    {
        var manager = CreateManager();
        var previousSession = await manager.SignInAsync(Email, Cloud, CancellationToken);
        if (isAuthenticationRefused)
        {
            _authenticator.Error = ServiceErrors.SignInFailed(new InvalidOperationException("AADSTS50105"));
        }
        else
        {
            _handler.Cluster = () => new HttpResponseMessage(HttpStatusCode.ServiceUnavailable);
        }

        var session = await manager.SignInAsync(OtherEmail, Cloud, CancellationToken);

        var code = isAuthenticationRefused ? "sign-in-failed" : "service-unavailable";
        Assert.Equal($"power-bi/service/{code}", session.Error?.Code);
        Assert.Same(previousSession.Value, await manager.GetSessionAsync(CancellationToken));
        Assert.Equal(Email, AccountFile.Read()?.Email);
    }

    [Fact]
    public async Task SignIn_ReportsAccountThatCannotBeSaved()
    {
        Directory.CreateDirectory(Path.Combine(_folder.Path, "powerbi-account.bin"));
        var manager = CreateManager();

        var session = await manager.SignInAsync(Email, Cloud, CancellationToken);

        Assert.Equal("power-bi/service/account-not-saved", session.Error?.Code);
        Assert.Null(await manager.GetSessionAsync(CancellationToken));
    }

    [Fact]
    public async Task SignIn_EndsWhenCanceledAndCanStartAgain()
    {
        _authenticator.IsWindowOpen = true;
        var manager = CreateManager();
        using var cancellation = new CancellationTokenSource();
        var signIn = manager.SignInAsync(Email, Cloud, cancellation.Token);

        await cancellation.CancelAsync();

        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => signIn);
        Assert.Null(await manager.GetSessionAsync(CancellationToken));
        Assert.True((await manager.SignInAsync(Email, Cloud, CancellationToken)).IsSuccess);
    }

    [Fact]
    public async Task SignIn_RunsOneAtATime()
    {
        _authenticator.IsWindowOpen = true;
        var manager = CreateManager();
        var first = manager.SignInAsync(Email, Cloud, CancellationToken);
        var second = manager.SignInAsync(OtherEmail, Cloud, CancellationToken);

        await Task.Delay(TimeSpan.FromMilliseconds(100), CancellationToken);

        Assert.Single(_authenticator.Requests);
        _authenticator.IsWindowOpen = false;
        await Task.WhenAll(first, second);
        Assert.Equal([Email, OtherEmail], _authenticator.Requests.Select(request => request.Email));
    }

    [Fact]
    public async Task GetSession_RestoresAccountWithoutAskingUser()
    {
        await CreateManager().SignInAsync(Email, Cloud, CancellationToken);

        var nextManager = CreateManager();

        var session = await nextManager.GetSessionAsync(CancellationToken);

        Assert.True(session?.IsSignedIn);
        Assert.Equal(Email, session?.Account.Email);
        Assert.Single(_authenticator.Requests);
        var request = Assert.Single(_authenticator.SilentRequests);
        Assert.Equal(FakeServiceAuthenticator.GetRefreshToken(Email), Encoding.UTF8.GetString(request.TokenCache));
        Assert.Equal(FakeServiceAuthenticator.GetRefreshToken(Email, renewals: 1), ReadRefreshToken());
        // The second call doesn't restore it again.
        Assert.Same(session, await nextManager.GetSessionAsync(CancellationToken));
        Assert.Single(_authenticator.SilentRequests);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task GetSession_OnlyRemembersAccountThatCannotBeRenewed(bool isRefused)
    {
        _handler.Clouds = [Cloud, "ChinaCloud"];
        await CreateManager().SignInAsync(Email, "ChinaCloud", CancellationToken);

        if (isRefused)
        {
            _authenticator.SilentError = ServiceErrors.SignInRequired;
        }
        else
        {
            _handler.Cluster = () => throw new HttpRequestException(HttpRequestError.NameResolutionError);
        }

        var nextManager = CreateManager();

        var session = await nextManager.GetSessionAsync(CancellationToken);

        Assert.False(session?.IsSignedIn);
        Assert.Equal(Email, session?.Account.Email);
        Assert.NotNull(AccountFile.Read());
        Assert.Equal("ChinaCloud", session?.Account.Cloud.Name);
        Assert.Equal([Cloud, "ChinaCloud"], session?.Account.Clouds.Select(cloud => cloud.Name));
        Assert.Single(_authenticator.Requests);
        // The user can sign in again without a new discovery.
        _authenticator.SilentError = null;
        _handler.Cluster = null;
        var discoveries = _handler.Requests.Count(request => request.Address.Query.StartsWith("?user=", default));
        Assert.True((await nextManager.SignInAsync(Email, "ChinaCloud", CancellationToken)).IsSuccess);
        Assert.Equal(
            discoveries,
            _handler.Requests.Count(request => request.Address.Query.StartsWith("?user=", default)));
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task GetSession_TriesAgainAfterOfflineStart(bool canRenewToken)
    {
        await CreateManager().SignInAsync(Email, Cloud, CancellationToken);
        if (canRenewToken)
        {
            _handler.Cluster = () => throw new HttpRequestException(HttpRequestError.NameResolutionError);
        }
        else
        {
            _authenticator.SilentError = ServiceErrors.NotConnected(new HttpRequestException());
        }

        var nextManager = CreateManager();
        Assert.False((await nextManager.GetSessionAsync(CancellationToken))?.IsSignedIn);

        _handler.Cluster = null;
        _authenticator.SilentError = null;

        Assert.True((await nextManager.GetSessionAsync(CancellationToken))?.IsSignedIn);
        Assert.Single(_authenticator.Requests);
    }

    [Fact]
    public async Task StartOperation_RestoresAccountAfterOfflineStart()
    {
        await CreateManager().SignInAsync(Email, Cloud, CancellationToken);
        _authenticator.SilentError = ServiceErrors.NotConnected(new HttpRequestException());
        var nextManager = CreateManager();
        await nextManager.GetSessionAsync(CancellationToken);

        var offline = await nextManager.StartOperationAsync(CancellationToken);
        _authenticator.SilentError = null;
        var online = await nextManager.StartOperationAsync(CancellationToken);

        // Only the connection was missing, so the user doesn't have to sign in again.
        Assert.Equal("power-bi/service/not-connected", offline.Error?.Code);
        Assert.True(online.IsSuccess);
        Assert.Single(_authenticator.Requests);
    }

    [Fact]
    public async Task GetSession_TriesAgainAfterPageReload()
    {
        await CreateManager().SignInAsync(Email, Cloud, CancellationToken);
        var nextManager = CreateManager();
        using var cancellation = new CancellationTokenSource();
        _handler.Cluster = () =>
        {
            // The page goes away while Bravo restores the account.
            cancellation.Cancel();

            throw new OperationCanceledException(cancellation.Token);
        };

        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => nextManager.GetSessionAsync(cancellation.Token));

        _handler.Cluster = null;
        Assert.True((await nextManager.GetSessionAsync(CancellationToken))?.IsSignedIn);
    }

    [Fact]
    public async Task GetSession_OnlyRemembersAccountIfDiscoveryAddressIsWrong()
    {
        await CreateManager().SignInAsync(Email, Cloud, CancellationToken);
        var policies = new ApplicationPolicies
        {
            PowerBIDiscoveryAddress = PolicyErrors.InvalidDiscoveryAddress("HKEY_LOCAL_MACHINE", "api.powerbigov.us"),
        };
        var nextManager = CreateManager(policies);
        var requests = _handler.Requests.Count;

        var session = await nextManager.GetSessionAsync(CancellationToken);
        var signIn = await nextManager.SignInAsync(Email, Cloud, CancellationToken);

        Assert.Equal(Email, session?.Account.Email);
        Assert.False(session?.IsSignedIn);
        Assert.Equal("policies/invalid-discovery-address", signIn.Error?.Code);
        // Nothing left the computer.
        Assert.Equal(requests, _handler.Requests.Count);
        Assert.Empty(_authenticator.SilentRequests);
        Assert.Single(_authenticator.Requests);
    }

    [Fact]
    public async Task GetSession_IgnoresDamagedFile()
    {
        File.WriteAllText(Path.Combine(_folder.Path, "powerbi-account.bin"), "damaged");
        var manager = CreateManager();

        Assert.Null(await manager.GetSessionAsync(CancellationToken));
    }

    [Fact]
    public async Task SignOut_ForgetsAccountTokensAndPhoto()
    {
        var manager = CreateManager();
        await SignInWithPhotoAsync(manager, Email);

        var result = await manager.SignOutAsync(CancellationToken);

        Assert.True(result.IsSuccess);
        Assert.Empty(_folder.GetFileNames());
        Assert.Null(await manager.GetSessionAsync(CancellationToken));
        Assert.Null(await manager.GetPhotoAsync(CancellationToken));
        Assert.Equal(ServiceErrors.SignInRequired, (await GetTokenAsync(manager)).Error);
        // Even the next sign-in with the same account starts from nothing.
        await manager.SignInAsync(Email, Cloud, CancellationToken);
        Assert.Empty(_authenticator.Requests[^1].TokenCache);
    }

    [Fact]
    public async Task SignOut_KeepsSessionIfFileCannotBeDeleted()
    {
        Assert.SkipUnless(OperatingSystem.IsWindows(), "Linux deletes files that are open.");
        var manager = CreateManager();
        await manager.SignInAsync(Email, Cloud, CancellationToken);
        var path = Path.Combine(_folder.Path, "powerbi-account.bin");
        using (new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read))
        {
            var result = await manager.SignOutAsync(CancellationToken);

            Assert.Equal("power-bi/service/account-not-deleted", result.Error?.Code);
            Assert.True((await manager.GetSessionAsync(CancellationToken))?.IsSignedIn);
        }

        Assert.True((await manager.SignOutAsync(CancellationToken)).IsSuccess);
        Assert.Null(await manager.GetSessionAsync(CancellationToken));
    }

    [Fact]
    public async Task GetToken_RenewsTokenWithoutAskingUser()
    {
        var manager = CreateManager();
        await manager.SignInAsync(Email, Cloud, CancellationToken);

        var token = await GetTokenAsync(manager);

        Assert.Equal(FakeServiceAuthenticator.GetAccessToken(Email), token.Value.Value);
        Assert.Equal(Cloud, token.Value.Cloud.Name);
        Assert.Single(_authenticator.Requests);
    }

    [Fact]
    public async Task GetToken_KeepsSessionWhileComputerIsOffline()
    {
        var manager = CreateManager();
        await manager.SignInAsync(Email, Cloud, CancellationToken);
        _authenticator.SilentError = ServiceErrors.NotConnected(new HttpRequestException());

        var token = await GetTokenAsync(manager);

        Assert.Equal("power-bi/service/not-connected", token.Error?.Code);
        Assert.True((await manager.GetSessionAsync(CancellationToken))?.IsSignedIn);
        _authenticator.SilentError = null;
        Assert.True((await GetTokenAsync(manager)).IsSuccess);
        Assert.Single(_authenticator.Requests);
    }

    [Fact]
    public async Task GetToken_OnlyRemembersAccountIfUserHasToSignInAgain()
    {
        var manager = CreateManager();
        await manager.SignInAsync(Email, Cloud, CancellationToken);
        _authenticator.SilentError = ServiceErrors.SignInRequired;

        var token = await GetTokenAsync(manager);

        Assert.Equal(ServiceErrors.SignInRequired, token.Error);
        var session = await manager.GetSessionAsync(CancellationToken);
        Assert.Equal(Email, session?.Account.Email);
        Assert.False(session?.IsSignedIn);
        Assert.True((await manager.SignInAsync(Email, Cloud, CancellationToken)).Value.IsSignedIn);
    }

    [Fact]
    public async Task GetToken_SavesRenewedTokens()
    {
        var manager = CreateManager();
        await manager.SignInAsync(Email, Cloud, CancellationToken);

        await GetTokenAsync(manager);

        Assert.Equal(FakeServiceAuthenticator.GetRefreshToken(Email, renewals: 1), ReadRefreshToken());
        await GetTokenAsync(manager);
        Assert.Equal(FakeServiceAuthenticator.GetRefreshToken(Email, renewals: 2), ReadRefreshToken());
        Assert.Equal(
            FakeServiceAuthenticator.GetRefreshToken(Email, renewals: 1),
            Encoding.UTF8.GetString(_authenticator.SilentRequests[1].TokenCache));
    }

    [Fact]
    public async Task SignIn_ForgetsBrowserTokensOfAccountThatSignsInThroughWindows()
    {
        var manager = CreateManager();
        CreateSettingsFile().Save(new UserSettings
        {
            UseSystemBrowserForAuthentication = true,
        });
        await manager.SignInAsync(Email, Cloud, CancellationToken);
        CreateSettingsFile().Save(UserSettings.Default);

        await manager.SignInAsync(Email, Cloud, CancellationToken);

        Assert.Empty(_authenticator.Requests[^1].TokenCache);
    }

    [Fact]
    public async Task GetPhoto_ReturnsLastPhotoIfServiceFails()
    {
        await SignInWithPhotoAsync(CreateManager(), Email);

        _handler.Photo = () => new HttpResponseMessage(HttpStatusCode.NotFound);
        var nextManager = CreateManager();
        await nextManager.GetSessionAsync(CancellationToken);

        var photo = await nextManager.GetPhotoAsync(CancellationToken);

        Assert.Equal(FakeServiceHandler.PhotoData, photo?.Data);
    }

    [Fact]
    public async Task GetPhoto_SendsTokenOnlyToItsCloud()
    {
        _handler.CloudsOfAccounts[OtherEmail] = ["USGovCloud"];
        var manager = CreateManager();
        await manager.SignInAsync(Email, Cloud, CancellationToken);
        _authenticator.IsWindowOpen = true;
        var signIn = manager.SignInAsync(OtherEmail, "USGovCloud", CancellationToken);

        // It waits for the sign-in, which changes the account.
        var photo = manager.GetPhotoAsync(CancellationToken);
        _authenticator.IsWindowOpen = false;
        await Task.WhenAll(signIn, photo);

        Assert.All(_handler.Requests.Where(request => request.Authorization is not null), request =>
        {
            var isOther = request.Address.Host == new Uri(FakeServiceHandler.GetBackendAddress("USGovCloud")).Host;
            var accessToken = FakeServiceAuthenticator.GetAccessToken(isOther ? OtherEmail : Email);
            Assert.Equal($"Bearer {accessToken}", request.Authorization);
        });
    }

    [Fact]
    public async Task GetPhoto_IgnoresPhotoOfAccountThatSignedOut()
    {
        var manager = CreateManager();
        await manager.SignInAsync(Email, Cloud, CancellationToken);
        using var isSignedOut = new ManualResetEventSlim();
        _handler.Photo = () =>
        {
            isSignedOut.Wait(TimeSpan.FromSeconds(10), CancellationToken);

            return FakeServiceHandler.CreatePhotoResponse();
        };
        var photo = Task.Run(() => manager.GetPhotoAsync(CancellationToken), CancellationToken);
        await Wait.UntilAsync(
            () => _handler.Requests.Any(request => request.Address.AbsolutePath.Contains("userPhoto")));

        await manager.SignOutAsync(CancellationToken);
        isSignedOut.Set();

        Assert.Null(await photo);
        Assert.Empty(_folder.GetFileNames());
    }

    [Fact]
    public async Task StartOperation_RequiresSignIn()
    {
        var manager = CreateManager();

        var operation = await manager.StartOperationAsync(CancellationToken);

        Assert.Equal(ServiceErrors.SignInRequired, operation.Error);
        Assert.True((await manager.SignOutAsync(CancellationToken)).IsSuccess);
    }

    [Fact]
    public async Task StartOperation_LocksAccountUntilLastOperationEnds()
    {
        var manager = CreateManager();
        await manager.SignInAsync(Email, Cloud, CancellationToken);
        var first = (await manager.StartOperationAsync(CancellationToken)).Value;
        var second = (await manager.StartOperationAsync(CancellationToken)).Value;

        var signOut = await manager.SignOutAsync(CancellationToken);
        var signIn = await manager.SignInAsync(OtherEmail, Cloud, CancellationToken);

        Assert.Equal(ServiceErrors.OperationInProgress, signOut.Error);
        Assert.Equal(ServiceErrors.OperationInProgress, signIn.Error);
        // Bravo doesn't even show the sign-in window for the other account.
        Assert.Single(_authenticator.Requests);
        Assert.Equal(Email, (await manager.GetSessionAsync(CancellationToken))?.Account.Email);

        first.Dispose();
        first.Dispose();
        Assert.False((await manager.SignOutAsync(CancellationToken)).IsSuccess);
        second.Dispose();
        Assert.True((await manager.SignOutAsync(CancellationToken)).IsSuccess);
    }

    [Fact]
    public async Task StartOperation_LetsSameAccountSignInAgain()
    {
        var manager = CreateManager();
        await manager.SignInAsync(Email, Cloud, CancellationToken);
        using var operation = (await manager.StartOperationAsync(CancellationToken)).Value;

        var sameAccount = await manager.SignInAsync(Email.ToUpperInvariant(), Cloud, CancellationToken);
        _authenticator.ChosenEmail = OtherEmail;
        var chosenAccount = await manager.SignInAsync(Email, Cloud, CancellationToken);

        Assert.True(sameAccount.IsSuccess);
        Assert.Equal(ServiceErrors.OperationInProgress, chosenAccount.Error);
        Assert.Equal(Email.ToUpperInvariant(), AccountFile.Read()?.Email);
    }

    [Fact]
    public async Task GetToken_ThrowsAfterOperationEnds()
    {
        var manager = CreateManager();
        await manager.SignInAsync(Email, Cloud, CancellationToken);
        var operation = (await manager.StartOperationAsync(CancellationToken)).Value;
        operation.Dispose();
        await manager.SignInAsync(OtherEmail, Cloud, CancellationToken);

        await Assert.ThrowsAsync<ObjectDisposedException>(() => operation.GetTokenAsync(CancellationToken));
    }

    private static async Task<Result<ServiceToken>> GetTokenAsync(ServiceSignInManager manager)
    {
        var start = await manager.StartOperationAsync(CancellationToken);
        if (!start.IsSuccess)
        {
            return start.Error;
        }

        using var operation = start.Value;

        return await operation.GetTokenAsync(CancellationToken);
    }

    private ServiceSignInManager CreateManager(ApplicationPolicies? policies = null)
    {
        policies ??= ApplicationPolicies.None;
        var client = new ServiceClient(_httpClient, policies);

        return new ServiceSignInManager(_authenticator, client, AccountFile, CreateSettingsFile(), policies);
    }

    private UserSettingsFile CreateSettingsFile()
    {
        return new UserSettingsFile(new DataFolder(_folder.Path));
    }

    private string ReadRefreshToken()
    {
        return Encoding.UTF8.GetString(AccountFile.Read()!.TokenCache);
    }

    private static async Task SignInWithPhotoAsync(ServiceSignInManager manager, string email)
    {
        await manager.SignInAsync(email, Cloud, CancellationToken);
        Assert.NotNull(await manager.GetPhotoAsync(CancellationToken));
    }
}
