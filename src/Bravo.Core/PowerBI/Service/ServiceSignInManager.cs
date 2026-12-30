using System;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Bravo.Core.Policies;
using Bravo.Core.Settings;
using Bravo.Core.Threading;

namespace Bravo.Core.PowerBI.Service;

/// <summary>
/// Signs the user in to and out of the Power BI service, and remembers one account between runs.
/// </summary>
internal sealed class ServiceSignInManager(
    IServiceAuthenticator authenticator,
    ServiceClient client,
    ServiceAccountFile accountFile,
    UserSettingsFile settingsFile,
    ApplicationPolicies policies)
{
    // The user can't sign in or out while Bravo renews a token, so don't wait long for a network that hangs.
    private static readonly TimeSpan s_renewalTimeout = TimeSpan.FromSeconds(15);

    private readonly ServiceAccountFile _accountFile = accountFile;
    private readonly IServiceAuthenticator _authenticator = authenticator;
    private readonly ServiceClient _client = client;
    private readonly ApplicationPolicies _policies = policies;
    private readonly SemaphoreSlim _semaphore = new(initialCount: 1);
    private readonly UserSettingsFile _settingsFile = settingsFile;
    private bool _isRestored;
    private DiscoveredAccount? _lastDiscovered;
    private int _operationCount;
    private ServiceSession? _session;

    /// <summary>
    /// Returns the current session, or <see langword="null"/> if there's no account. The first call restores the
    /// account of the last run without showing anything. If the service can't be reached, the next call tries again.
    /// </summary>
    public async Task<ServiceSession?> GetSessionAsync(CancellationToken cancellationToken)
    {
        using var scope = await _semaphore.EnterScopeAsync(cancellationToken);

        await EnsureSessionRestoredAsync(cancellationToken);

        return _session;
    }

    /// <summary>
    /// Starts an operation that uses the current session, or returns <see cref="ServiceErrors.SignInRequired"/> if the
    /// user has to sign in first. Dispose the operation as soon as it ends, because the user can't sign out or change
    /// account until then.
    /// </summary>
    public async Task<Result<ServiceOperation>> StartOperationAsync(CancellationToken cancellationToken)
    {
        using var scope = await _semaphore.EnterScopeAsync(cancellationToken);

        // The computer may have been offline when Bravo started.
        var restoration = await EnsureSessionRestoredAsync(cancellationToken);
        if (_session is not { IsSignedIn: true })
        {
            return restoration.Error ?? ServiceErrors.SignInRequired;
        }

        Interlocked.Increment(ref _operationCount);

        return new ServiceOperation(this, _session.ClusterAddress);
    }

    /// <summary>
    /// Ends an operation. When none is running, the user can sign out or change account again. To end an operation,
    /// dispose it instead of calling this method.
    /// </summary>
    public void EndOperation()
    {
        Interlocked.Decrement(ref _operationCount);
    }

    public async Task<Result<ServiceCloud[]>> DiscoverCloudsAsync(string email, CancellationToken cancellationToken)
    {
        var clouds = await _client.DiscoverCloudsAsync(email, cancellationToken);
        if (clouds.IsSuccess)
        {
            _lastDiscovered = new DiscoveredAccount(email, clouds.Value);
        }

        return clouds;
    }

    /// <summary>
    /// Signs the user in and remembers the account in place of the previous one. If anything fails, the previous
    /// session stays as it was. While an operation is running, only the account that it uses can sign in.
    /// </summary>
    public async Task<Result<ServiceSession>> SignInAsync(
        string email,
        string cloudName,
        CancellationToken cancellationToken)
    {
        using var scope = await _semaphore.EnterScopeAsync(cancellationToken);

        // Bravo already knows the clouds of a remembered account, but they may come from another address.
        if (!_client.DiscoveryAddress.IsSuccess)
        {
            return _client.DiscoveryAddress.Error;
        }

        if (IsAnotherAccountInUse(email, cloudName))
        {
            return ServiceErrors.OperationInProgress;
        }

        var clouds = await GetCloudsAsync(email, cancellationToken);
        if (!clouds.IsSuccess)
        {
            return clouds.Error;
        }

        var cloud = clouds.Value.FirstOrDefault(cloud => cloud.Name == cloudName);
        if (cloud is null)
        {
            return ServiceErrors.AccountNotFound;
        }

        var request = CreateRequest(email, cloud);
        var authentication = await _authenticator.AuthenticateAsync(request, cancellationToken);
        if (!authentication.IsSuccess)
        {
            return authentication.Error;
        }

        // The user can choose another account in the sign-in window.
        if (IsAnotherAccountInUse(authentication.Value.Token.Email, cloudName))
        {
            return ServiceErrors.OperationInProgress;
        }

        var account = CreateAccount(request, authentication.Value, clouds.Value);

        return await StartSessionAsync(account, authentication.Value.Token, cancellationToken);
    }

    /// <summary>
    /// Forgets the account, its tokens and its photo. The account stays signed in to Windows and to other programs. If
    /// the file can't be deleted, or an operation is running, the user stays signed in and can try again.
    /// </summary>
    public async Task<Result> SignOutAsync(CancellationToken cancellationToken)
    {
        using var scope = await _semaphore.EnterScopeAsync(cancellationToken);

        if (_operationCount > 0)
        {
            return ServiceErrors.OperationInProgress;
        }

        var deletion = _accountFile.Delete();
        if (deletion.IsSuccess)
        {
            _session = null;
        }

        return deletion;
    }

    /// <summary>
    /// Returns a valid token for an operation, or <see cref="ServiceErrors.SignInRequired"/> if the user has to sign in
    /// to renew it. Throws if the operation has ended, because the user may have changed account since then.
    /// </summary>
    public async Task<Result<ServiceToken>> GetTokenAsync(
        ServiceOperation operation,
        bool forceRefresh,
        CancellationToken cancellationToken)
    {
        using var scope = await _semaphore.EnterScopeAsync(cancellationToken);

        ObjectDisposedException.ThrowIf(operation.IsDisposed, operation);

        return await GetSessionTokenAsync(forceRefresh, cancellationToken);
    }

    /// <summary>
    /// Returns the photo of the account. If the service doesn't return it, returns the last one that it did, if any.
    /// </summary>
    public async Task<ServicePhoto?> GetPhotoAsync(CancellationToken cancellationToken)
    {
        var token = await GetTokenForPhotoAsync(cancellationToken);
        if (!token.IsSuccess)
        {
            return _session?.Account.Photo;
        }

        // Call the service outside the lock, so that a sign-out doesn't wait for the photo.
        var photo = await _client.GetPhotoAsync(token.Value, cancellationToken);

        using var scope = await _semaphore.EnterScopeAsync(cancellationToken);

        // Meanwhile, the user may have signed out or changed account.
        if (photo is not null
            && FindKnownAccount(token.Value.Email) is { } account
            && !photo.Data.AsSpan().SequenceEqual(account.Photo?.Data))
        {
            UpdateAccount(account with { Photo = photo });
        }

        return _session?.Account.Photo;
    }

    private async Task<Result<ServiceAuthentication>> AuthenticateSilentlyAsync(
        ServiceAuthenticationRequest request,
        CancellationToken cancellationToken)
    {
        using var cancellation = cancellationToken.CreateLinkedTokenSource(s_renewalTimeout);
        try
        {
            return await _authenticator.AuthenticateSilentlyAsync(request, cancellation.Token);
        }
        catch (OperationCanceledException exception) when (!cancellationToken.IsCancellationRequested)
        {
            return ServiceErrors.NotResponding(exception);
        }
    }

    private ServiceAccount CreateAccount(
        ServiceAuthenticationRequest request,
        ServiceAuthentication authentication,
        ServiceCloud[] clouds)
    {
        var email = authentication.Token.Email;
        // The user can choose another account in the sign-in window. Bravo then knows only the cloud that they used.
        var isRequestedAccount = string.Equals(request.Email, email, StringComparison.OrdinalIgnoreCase);

        return new ServiceAccount
        {
            Email = email,
            Name = authentication.Name,
            Cloud = request.Cloud,
            Clouds = isRequestedAccount ? clouds : [request.Cloud],
            Photo = FindKnownAccount(email)?.Photo,
            UseSystemBrowser = request.UseSystemBrowser,
            TokenCache = authentication.TokenCache,
        };
    }

    private ServiceAuthenticationRequest CreateRequest(string email, ServiceCloud cloud)
    {
        var useSystemBrowser = _policies.UseSystemBrowserForAuthentication
            ?? _settingsFile.Read().Settings.UseSystemBrowserForAuthentication;
        var account = FindKnownAccount(email);
        // Otherwise, the tokens from the browser would stay in the file of an account that signs in through Windows.
        var tokenCache = account?.UseSystemBrowser == useSystemBrowser ? account.TokenCache : [];

        return new ServiceAuthenticationRequest(cloud, email, useSystemBrowser, tokenCache);
    }

    private ServiceAccount? FindKnownAccount(string email)
    {
        return _session is not null && _session.Account.HasEmail(email) ? _session.Account : null;
    }

    /// <summary>
    /// Returns the clouds that Bravo already knows for an account, or asks the service.
    /// </summary>
    private async Task<Result<ServiceCloud[]>> GetCloudsAsync(string email, CancellationToken cancellationToken)
    {
        // Read it once: a discovery that ends meanwhile can replace it.
        if (_lastDiscovered is { } discovered
            && string.Equals(discovered.Email, email, StringComparison.OrdinalIgnoreCase))
        {
            return discovered.Clouds;
        }

        return FindKnownAccount(email) is { } account
            ? account.Clouds
            : await DiscoverCloudsAsync(email, cancellationToken);
    }

    /// <summary>
    /// Returns a token without starting an operation, so that a slow download of the photo doesn't prevent the user
    /// from signing out.
    /// </summary>
    private async Task<Result<ServiceToken>> GetTokenForPhotoAsync(CancellationToken cancellationToken)
    {
        using var scope = await _semaphore.EnterScopeAsync(cancellationToken);

        return await GetSessionTokenAsync(forceRefresh: false, cancellationToken);
    }

    private async Task<Result<ServiceToken>> GetSessionTokenAsync(
        bool forceRefresh,
        CancellationToken cancellationToken)
    {
        if (_session is not { IsSignedIn: true } session)
        {
            return ServiceErrors.SignInRequired;
        }

        var token = await RenewTokenAsync(session, forceRefresh, cancellationToken);
        if (token.Error == ServiceErrors.SignInRequired)
        {
            _session = new ServiceSession(session.Account, ClusterAddress: null);
        }

        return token;
    }

    /// <summary>
    /// Determines whether an operation is running with an account other than the given one.
    /// </summary>
    private bool IsAnotherAccountInUse(string email, string cloudName)
    {
        return _operationCount > 0 && FindKnownAccount(email)?.Cloud.Name != cloudName;
    }

    private async Task<Result<ServiceToken>> RenewTokenAsync(
        ServiceSession session,
        bool forceRefresh,
        CancellationToken cancellationToken)
    {
        var account = session.Account;
        var request = new ServiceAuthenticationRequest(
            account.Cloud,
            account.Email,
            account.UseSystemBrowser,
            account.TokenCache,
            forceRefresh);
        var authentication = await AuthenticateSilentlyAsync(request, cancellationToken);
        if (!authentication.IsSuccess)
        {
            return authentication.Error;
        }

        var tokenCache = authentication.Value.TokenCache;
        if (!tokenCache.AsSpan().SequenceEqual(account.TokenCache))
        {
            UpdateAccount(account with { TokenCache = tokenCache });
        }

        return authentication.Value.Token;
    }

    /// <summary>
    /// Restores the account of the last run, unless an earlier call has already done it. If this returns an error, the
    /// next call tries again.
    /// </summary>
    private async Task<Result> EnsureSessionRestoredAsync(CancellationToken cancellationToken)
    {
        if (_isRestored)
        {
            return Result.Success;
        }

        var restoration = await RestoreSessionAsync(cancellationToken);
        _isRestored = restoration.IsSuccess;

        return restoration;
    }

    /// <summary>
    /// Restores the account of the last run. This also succeeds if there's no account or the user has to sign in again,
    /// because another attempt wouldn't change that.
    /// </summary>
    private async Task<Result> RestoreSessionAsync(CancellationToken cancellationToken)
    {
        var account = _accountFile.Read();
        if (account is null)
        {
            return Result.Success;
        }

        _session = new ServiceSession(account, ClusterAddress: null);
        if (!_client.DiscoveryAddress.IsSuccess)
        {
            return Result.Success;
        }

        using var cancellation = cancellationToken.CreateLinkedTokenSource(s_renewalTimeout);
        try
        {
            var token = await RenewTokenAsync(_session, forceRefresh: false, cancellation.Token);
            if (!token.IsSuccess)
            {
                return token.Error == ServiceErrors.SignInRequired ? Result.Success : token.Error;
            }

            var clusterAddress = await _client.GetClusterAddressAsync(token.Value, cancellation.Token);
            if (!clusterAddress.IsSuccess)
            {
                return clusterAddress.Error;
            }

            _session = new ServiceSession(_session.Account, clusterAddress.Value);

            return Result.Success;
        }
        catch (OperationCanceledException exception) when (!cancellationToken.IsCancellationRequested)
        {
            return ServiceErrors.NotResponding(exception);
        }
    }

    private async Task<Result<ServiceSession>> StartSessionAsync(
        ServiceAccount account,
        ServiceToken token,
        CancellationToken cancellationToken)
    {
        var clusterAddress = await _client.GetClusterAddressAsync(token, cancellationToken);
        if (!clusterAddress.IsSuccess)
        {
            return clusterAddress.Error;
        }

        var saving = _accountFile.Save(account);
        if (!saving.IsSuccess)
        {
            return saving.Error;
        }

        _session = new ServiceSession(account, clusterAddress.Value);
        _isRestored = true;

        return _session;
    }

    private void UpdateAccount(ServiceAccount account)
    {
        _session = new ServiceSession(account, _session!.ClusterAddress);
        // If this fails, the file still holds the same account, as it was at the last sign-in.
        _ = _accountFile.Save(account);
    }

    private sealed record DiscoveredAccount(string Email, ServiceCloud[] Clouds);
}
