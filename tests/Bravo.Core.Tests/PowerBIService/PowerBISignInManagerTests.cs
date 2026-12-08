using System;
using System.Threading;
using System.Threading.Tasks;
using Bravo.Core.Errors;
using Bravo.Core.Policies;
using Bravo.Core.PowerBIService;
using Bravo.Core.Settings;
using Microsoft.Extensions.Time.Testing;
using NSubstitute;
using NSubstitute.ExceptionExtensions;
using Xunit;

namespace Bravo.Core.Tests.PowerBIService;

public sealed class PowerBISignInManagerTests
{
    private const string Email = "user@bravo.test";
    private const string EnvironmentName = "GlobalCloud";

    private static readonly PowerBIEnvironment s_environment = new()
    {
        Name = EnvironmentName,
        Description = "Power BI",
        Authority = new Uri("https://login.bravo.test/common"),
        ClientId = "11111111-2222-3333-4444-555555555555",
        Resource = "https://analysis.bravo.test/powerbi/api",
        ServiceAddress = new Uri("https://api.bravo.test/"),
    };

    private static readonly Uri s_clusterAddress = new("https://cluster.bravo.test/");

    private readonly IPowerBIGlobalServiceClient _globalServiceClient = Substitute.For<IPowerBIGlobalServiceClient>();
    private readonly IEntraSignInClient _signInClient = Substitute.For<IEntraSignInClient>();
    private readonly IUserSettingsStore _settingsStore = Substitute.For<IUserSettingsStore>();
    private readonly FakeTimeProvider _timeProvider = new();
    private readonly PowerBIAccessToken _accessToken = new("test-access-token", DateTimeOffset.MaxValue);
    private readonly IPowerBICredential _credential;

    public PowerBISignInManagerTests()
    {
        _credential = CreateCredential(Email, _accessToken);
        _settingsStore.Current.Returns(UserSettings.Default);
        _globalServiceClient.DiscoverEnvironmentsAsync(Email, Arg.Any<CancellationToken>())
            .Returns([s_environment]);
        _globalServiceClient.GetClusterAddressAsync(s_environment, _accessToken, Arg.Any<CancellationToken>())
            .Returns(s_clusterAddress);
    }

    [Fact]
    public async Task SignInSilentlyAsync_TokensInTheCache_SetsTheProfileWithTheClusterAddress()
    {
        SetUpSilentSignIn(_credential);
        var manager = CreateManager();

        var profile = await manager.SignInSilentlyAsync(Email, EnvironmentName, TestContext.Current.CancellationToken);

        Assert.NotNull(profile);
        Assert.Same(profile, manager.GetRequiredProfile());
        Assert.Same(s_environment, profile.Environment);
        Assert.Equal(s_clusterAddress, profile.ClusterAddress);
        Assert.Equal(Email, profile.Account.UserPrincipalName);
        await _signInClient.DidNotReceive().SignInAsync(
            Arg.Any<PowerBIEnvironment>(), Arg.Any<string>(), Arg.Any<SignInMethod>(), Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task SignInSilentlyAsync_AccountNeedsAWindow_ReturnsNullAndKeepsTheProfile()
    {
        var manager = CreateManager();
        var previous = await SignInAnotherAccountAsync(manager);
        SetUpSilentSignIn(credential: null);

        var profile = await manager.SignInSilentlyAsync(Email, EnvironmentName, TestContext.Current.CancellationToken);

        Assert.Null(profile);
        Assert.Same(previous, manager.GetRequiredProfile());
    }

    [Fact]
    public async Task SignInAsync_AccountSignsIn_SetsTheProfile()
    {
        SetUpSignIn(Task.FromResult<IPowerBICredential?>(_credential));
        var manager = CreateManager();

        var profile = await manager.SignInAsync(Email, EnvironmentName, TestContext.Current.CancellationToken);

        Assert.NotNull(profile);
        Assert.Same(profile, manager.GetRequiredProfile());
        Assert.Same(_credential, profile.Credential);
        Assert.Equal(s_clusterAddress, profile.ClusterAddress);
    }

    [Fact]
    public async Task SignInAsync_EnvironmentNameInAnotherCase_SignsIn()
    {
        SetUpSignIn(Task.FromResult<IPowerBICredential?>(_credential));

        var profile = await CreateManager().SignInAsync(Email, "GLOBALCLOUD", TestContext.Current.CancellationToken);

        Assert.NotNull(profile);
    }

    [Fact]
    public async Task SignInAsync_EnvironmentThatTheAccountDoesNotHave_ThrowsSignInFailedWithoutSigningIn()
    {
        var exception = await Assert.ThrowsAsync<BravoException>(
            () => CreateManager().SignInAsync(Email, "AnotherCloud", TestContext.Current.CancellationToken));

        Assert.Equal(ErrorCode.SignInFailed, exception.Code);
        await _signInClient.DidNotReceive().SignInAsync(
            Arg.Any<PowerBIEnvironment>(), Arg.Any<string>(), Arg.Any<SignInMethod>(), Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task SignInAsync_UserClosesTheWindow_ReturnsNullAndKeepsTheProfile()
    {
        var manager = CreateManager();
        var previous = await SignInAnotherAccountAsync(manager);
        SetUpSignIn(Task.FromResult<IPowerBICredential?>(null));

        var profile = await manager.SignInAsync(Email, EnvironmentName, TestContext.Current.CancellationToken);

        Assert.Null(profile);
        Assert.Same(previous, manager.GetRequiredProfile());
    }

    [Fact]
    public async Task SignInAsync_ClusterLookupFails_ThrowsItAndKeepsTheProfile()
    {
        var manager = CreateManager();
        var previous = await SignInAnotherAccountAsync(manager);
        var failure = new BravoException(ErrorCode.ServiceRequestFailed, "The Power BI service returned status 500.");
        _globalServiceClient.GetClusterAddressAsync(s_environment, _accessToken, Arg.Any<CancellationToken>()).ThrowsAsync(failure);
        SetUpSignIn(Task.FromResult<IPowerBICredential?>(_credential));

        var exception = await Assert.ThrowsAsync<BravoException>(
            () => manager.SignInAsync(Email, EnvironmentName, TestContext.Current.CancellationToken));

        Assert.Same(failure, exception);
        Assert.Same(previous, manager.GetRequiredProfile());
    }

    // A policy that an administrator configured takes precedence over the user option in both directions.
    [Theory]
    [InlineData(null, false, SignInMethod.Broker)]
    [InlineData(null, true, SignInMethod.SystemBrowser)]
    [InlineData(true, false, SignInMethod.SystemBrowser)]
    [InlineData(true, true, SignInMethod.SystemBrowser)]
    [InlineData(false, false, SignInMethod.Broker)]
    [InlineData(false, true, SignInMethod.Broker)]
    public async Task SignInAsync_PolicyAndOption_SignInWithTheEffectiveMethod(
        bool? policy,
        bool option,
        SignInMethod expected)
    {
        _settingsStore.Current.Returns(UserSettings.Default with { UseSystemBrowserForAuthentication = option });
        SetUpSignIn(Task.FromResult<IPowerBICredential?>(_credential));
        var manager = CreateManager(new ApplicationPolicies { UseSystemBrowserForAuthentication = policy });

        await manager.SignInAsync(Email, EnvironmentName, TestContext.Current.CancellationToken);

        await _signInClient.Received(1).SignInAsync(s_environment, Email, expected, Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task SignInAsync_NotCompletedWithinFiveMinutes_ThrowsSignInTimedOut()
    {
        var pendingSignIn = new TaskCompletionSource<IPowerBICredential?>();
        SetUpSignIn(pendingSignIn.Task);
        var manager = CreateManager();

        var signIn = manager.SignInAsync(Email, EnvironmentName, TestContext.Current.CancellationToken);
        _timeProvider.Advance(TimeSpan.FromMinutes(5));

        var exception = await Assert.ThrowsAsync<BravoException>(() => signIn);
        Assert.Equal(ErrorCode.SignInTimedOut, exception.Code);
        Assert.Throws<BravoException>(manager.GetRequiredProfile);
    }

    // The sign-in library can keep its window open after the request is aborted. The request must still end,
    // and no other sign-in may open a second window until the first one closes.
    [Fact]
    public async Task SignInAsync_RequestAbortedWhileTheWindowIsOpen_ThrowsAndBlocksSignInsUntilTheWindowCloses()
    {
        var pendingSignIn = new TaskCompletionSource<IPowerBICredential?>();
        using var request = CancellationTokenSource.CreateLinkedTokenSource(TestContext.Current.CancellationToken);
        SetUpSignIn(pendingSignIn.Task);
        var manager = CreateManager();

        var signIn = manager.SignInAsync(Email, EnvironmentName, request.Token);
        await request.CancelAsync();

        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => signIn);
        var rejected = await Assert.ThrowsAsync<BravoException>(
            () => manager.SignInAsync(Email, EnvironmentName, TestContext.Current.CancellationToken));
        Assert.Equal(ErrorCode.SignInInProgress, rejected.Code);

        pendingSignIn.SetResult(null);
        SetUpSignIn(Task.FromResult<IPowerBICredential?>(_credential));
        var profile = await manager.SignInAsync(Email, EnvironmentName, TestContext.Current.CancellationToken);

        Assert.NotNull(profile);
    }

    // The web UI was told that nothing changed, so a sign-in that completes after its request stopped waiting
    // doesn't replace the profile.
    [Fact]
    public async Task SignInAsync_CompletesAfterTheRequestStoppedWaiting_DoesNotSetTheProfile()
    {
        var pendingSignIn = new TaskCompletionSource<IPowerBICredential?>();
        using var request = CancellationTokenSource.CreateLinkedTokenSource(TestContext.Current.CancellationToken);
        SetUpSignIn(pendingSignIn.Task);
        var manager = CreateManager();

        var signIn = manager.SignInAsync(Email, EnvironmentName, request.Token);
        await request.CancelAsync();
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => signIn);
        pendingSignIn.SetResult(_credential);

        Assert.Throws<BravoException>(manager.GetRequiredProfile);
        await manager.SignOutAsync(TestContext.Current.CancellationToken);
    }

    [Fact]
    public async Task SignInSilentlyAsync_WhileASignInWindowIsOpen_ThrowsSignInInProgress()
    {
        var manager = CreateManagerWithAnOpenSignInWindow();

        var exception = await Assert.ThrowsAsync<BravoException>(
            () => manager.SignInSilentlyAsync(Email, EnvironmentName, TestContext.Current.CancellationToken));

        Assert.Equal(ErrorCode.SignInInProgress, exception.Code);
    }

    [Fact]
    public async Task SignOutAsync_WhileASignInWindowIsOpen_ThrowsSignInInProgress()
    {
        var manager = CreateManagerWithAnOpenSignInWindow();

        var exception = await Assert.ThrowsAsync<BravoException>(
            () => manager.SignOutAsync(TestContext.Current.CancellationToken));

        Assert.Equal(ErrorCode.SignInInProgress, exception.Code);
    }

    // The profile ends before the token cache is updated, so that the application is signed out even if the
    // cache can't be updated.
    [Fact]
    public async Task SignOutAsync_SignedIn_EndsTheProfileAndThenSignsOutOfTheTokenCache()
    {
        var manager = CreateManager();
        await SignInAnotherAccountAsync(manager);
        Exception? profileDuringSignOut = null;
        _signInClient.SignOutAsync(s_environment, SignInMethod.Broker, Arg.Any<CancellationToken>())
            .Returns(_ =>
            {
                profileDuringSignOut = Record.Exception(manager.GetRequiredProfile);
                return Task.CompletedTask;
            });

        await manager.SignOutAsync(TestContext.Current.CancellationToken);

        var exception = Assert.IsType<BravoException>(profileDuringSignOut);
        Assert.Equal(ErrorCode.SignInRequired, exception.Code);
    }

    // The broker keeps the tokens of an account that signed in through it, so the sign-out must reach it.
    [Theory]
    [InlineData(false, true, SignInMethod.Broker)]
    [InlineData(true, false, SignInMethod.Broker)]
    [InlineData(true, true, SignInMethod.SystemBrowser)]
    public async Task SignOutAsync_OptionChangedSinceTheSignIn_SignsOutThroughTheBrokerIfEitherMethodIsTheBroker(
        bool optionAtSignIn,
        bool optionAtSignOut,
        SignInMethod expected)
    {
        var manager = CreateManager();
        _settingsStore.Current.Returns(UserSettings.Default with { UseSystemBrowserForAuthentication = optionAtSignIn });
        SetUpSignIn(Task.FromResult<IPowerBICredential?>(_credential));
        await manager.SignInAsync(Email, EnvironmentName, TestContext.Current.CancellationToken);
        _settingsStore.Current.Returns(UserSettings.Default with { UseSystemBrowserForAuthentication = optionAtSignOut });

        await manager.SignOutAsync(TestContext.Current.CancellationToken);

        await _signInClient.Received(1).SignOutAsync(s_environment, expected, Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task SignOutAsync_NotSignedIn_DoesNothing()
    {
        await CreateManager().SignOutAsync(TestContext.Current.CancellationToken);

        await _signInClient.DidNotReceive().SignOutAsync(
            Arg.Any<PowerBIEnvironment>(), Arg.Any<SignInMethod>(), Arg.Any<CancellationToken>());
    }

    [Fact]
    public void GetRequiredProfile_NotSignedIn_ThrowsSignInRequired()
    {
        var exception = Assert.Throws<BravoException>(CreateManager().GetRequiredProfile);

        Assert.Equal(ErrorCode.SignInRequired, exception.Code);
    }

    private static IPowerBICredential CreateCredential(string userPrincipalName, PowerBIAccessToken accessToken)
    {
        var credential = Substitute.For<IPowerBICredential>();
        credential.Account.Returns(new SignedInAccount { Id = $"{userPrincipalName}-id", UserPrincipalName = userPrincipalName });
        credential.GetAccessTokenAsync(Arg.Any<CancellationToken>()).Returns(accessToken);

        return credential;
    }

    private PowerBISignInManager CreateManager(ApplicationPolicies? policies = null)
    {
        return new PowerBISignInManager(
            _globalServiceClient,
            _signInClient,
            policies ?? ApplicationPolicies.None,
            _settingsStore,
            _timeProvider);
    }

    private PowerBISignInManager CreateManagerWithAnOpenSignInWindow()
    {
        SetUpSignIn(new TaskCompletionSource<IPowerBICredential?>().Task);
        var manager = CreateManager();
        _ = manager.SignInAsync(Email, EnvironmentName, TestContext.Current.CancellationToken);

        return manager;
    }

    private void SetUpSilentSignIn(IPowerBICredential? credential)
    {
        _signInClient.SignInSilentlyAsync(s_environment, Email, Arg.Any<SignInMethod>(), Arg.Any<CancellationToken>())
            .Returns(credential);
    }

    private void SetUpSignIn(Task<IPowerBICredential?> credential)
    {
        _signInClient.SignInAsync(s_environment, Email, Arg.Any<SignInMethod>(), Arg.Any<CancellationToken>())
            .Returns(credential);
    }

    // Signs in an account other than the one of the test, as an earlier sign-in would have.
    private async Task<PowerBIProfile> SignInAnotherAccountAsync(PowerBISignInManager manager)
    {
        SetUpSilentSignIn(CreateCredential("previous@bravo.test", _accessToken));

        return await manager.SignInSilentlyAsync(Email, EnvironmentName, TestContext.Current.CancellationToken)
            ?? throw new InvalidOperationException("The earlier sign-in failed.");
    }
}
