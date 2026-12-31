using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using Bravo.Core;
using Bravo.Core.PowerBI.Service;

namespace Bravo.Tests.Shared;

/// <summary>
/// Stands in for Microsoft's sign-in, which needs a person. It accepts any account, and gives each one a token of its
/// own.
/// </summary>
internal sealed class FakeServiceAuthenticator : IServiceAuthenticator
{
    /// <summary>
    /// The organization that every account belongs to.
    /// </summary>
    public const string TenantId = "99999999-0000-0000-0000-000000000000";

    private readonly ConcurrentQueue<ServiceAuthenticationRequest> _requests = new();
    private readonly ConcurrentQueue<ServiceAuthenticationRequest> _silentRequests = new();

    /// <summary>
    /// The account that the user chooses in the sign-in window, if it isn't the one that they typed.
    /// </summary>
    public string? ChosenEmail { get; set; }

    /// <summary>
    /// Why the user can't sign in, if they can't.
    /// </summary>
    public Error? Error { get; set; }

    /// <summary>
    /// Keeps the sign-in window open until a test sets it to <see langword="false"/> or the sign-in is canceled.
    /// </summary>
    public bool IsWindowOpen { get; set; }

    public string Name { get; set; } = "Contoso User";

    /// <summary>
    /// Why the token can't be renewed without the user, if it can't.
    /// </summary>
    public Error? SilentError { get; set; }

    /// <summary>
    /// When the tokens expire.
    /// </summary>
    public DateTimeOffset TokenExpiration { get; set; } = DateTimeOffset.MaxValue;

    public IReadOnlyList<ServiceAuthenticationRequest> Requests => [.. _requests];

    public IReadOnlyList<ServiceAuthenticationRequest> SilentRequests => [.. _silentRequests];

    public static string GetAccessToken(string email)
    {
        return $"access-token-of-{email}";
    }

    /// <summary>
    /// Returns the content of the token cache, which changes at every renewal.
    /// </summary>
    public static string GetRefreshToken(string email, int renewals = 0)
    {
        return $"refresh-token-of-{email}-{renewals}";
    }

    public async Task<Result<ServiceAuthentication>> AuthenticateAsync(
        ServiceAuthenticationRequest request,
        CancellationToken cancellationToken)
    {
        _requests.Enqueue(request);
        while (IsWindowOpen)
        {
            if (cancellationToken.IsCancellationRequested)
            {
                IsWindowOpen = false;
                cancellationToken.ThrowIfCancellationRequested();
            }

            await Task.Delay(TimeSpan.FromMilliseconds(10), CancellationToken.None);
        }

        return Error is null
            ? CreateAuthentication(ChosenEmail ?? request.Email, request.Cloud, renewals: 0)
            : Error;
    }

    public Task<Result<ServiceAuthentication>> AuthenticateSilentlyAsync(
        ServiceAuthenticationRequest request,
        CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        _silentRequests.Enqueue(request);
        Result<ServiceAuthentication> result = SilentError is null
            ? CreateAuthentication(request.Email, request.Cloud, _silentRequests.Count)
            : SilentError;

        return Task.FromResult(result);
    }

    private ServiceAuthentication CreateAuthentication(string email, ServiceCloud cloud, int renewals)
    {
        var token = new ServiceToken(GetAccessToken(email), TokenExpiration, email, TenantId, cloud);
        var tokenCache = Encoding.UTF8.GetBytes(GetRefreshToken(email, renewals));

        return new ServiceAuthentication(token, Name, tokenCache);
    }
}
