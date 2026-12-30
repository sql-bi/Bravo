using System;
using System.Net;
using System.Net.Http;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.AnalysisServices;

namespace Bravo.Core.PowerBI.Service;

/// <summary>
/// Represents an operation that uses the signed-in account. Until it's disposed, the user can't sign out or change
/// account, so all its tokens belong to the same account.
/// </summary>
internal sealed class ServiceOperation(ServiceSignInManager signInManager, Uri clusterAddress) : IDisposable
{
    private readonly ServiceSignInManager _signInManager = signInManager;
    private int _isDisposed;

    /// <summary>
    /// Gets the address of the cluster that serves the user's organization.
    /// </summary>
    public Uri ClusterAddress { get; } = clusterAddress;

    public bool IsDisposed => _isDisposed != 0;

    /// <summary>
    /// Gets the error of the last request for a token, or <see langword="null"/> if it succeeded. A library that
    /// requests a token while it's working doesn't report this error itself.
    /// </summary>
    public Error? TokenError { get; private set; }

    /// <summary>
    /// Returns a valid token for the account. Don't store it: call this method every time you need one.
    /// </summary>
    public async Task<Result<ServiceToken>> GetTokenAsync(CancellationToken cancellationToken)
    {
        var token = await _signInManager.GetTokenAsync(this, forceRefresh: false, cancellationToken);
        TokenError = token.Error;

        return token;
    }

    /// <summary>
    /// Returns a new token, even if the current one is still valid. A new token lasts at least an hour.
    /// </summary>
    public async Task<Result<ServiceToken>> RenewTokenAsync(CancellationToken cancellationToken)
    {
        var token = await _signInManager.GetTokenAsync(this, forceRefresh: true, cancellationToken);
        TokenError = token.Error;

        return token;
    }

    /// <summary>
    /// Returns a valid token to an Analysis Services client library, which requests it through a synchronous callback.
    /// If there's no valid token, this method throws, and <see cref="TokenError"/> gives the reason.
    /// </summary>
    public AccessToken GetAccessToken()
    {
        // The library also needs a token to cancel a query, after the caller has canceled everything else.
        var token = GetTokenAsync(CancellationToken.None).GetAwaiter().GetResult();

        return token.Value.ToAccessToken();
    }

    /// <summary>
    /// Calls the service with a token of the account. If the service refuses the token, renews it and tries again once.
    /// </summary>
    public async Task<Result<T>> CallAsync<T>(
        Func<ServiceToken, Task<Result<T>>> call,
        CancellationToken cancellationToken)
        where T : notnull
    {
        var token = await GetTokenAsync(cancellationToken);
        if (!token.IsSuccess)
        {
            return token.Error;
        }

        var result = await call(token.Value);
        var isTokenRefused =
            result.Error?.Exception is HttpRequestException { StatusCode: HttpStatusCode.Unauthorized };
        if (!isTokenRefused)
        {
            return result;
        }

        token = await RenewTokenAsync(cancellationToken);

        return token.IsSuccess ? await call(token.Value) : token.Error;
    }

    public void Dispose()
    {
        if (Interlocked.Exchange(ref _isDisposed, 1) == 0)
        {
            _signInManager.EndOperation();
        }
    }
}
