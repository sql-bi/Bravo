using System;
using System.Collections.Generic;
using System.Linq;
using System.Net.Http;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;
using Bravo.Core.Threading;
using Microsoft.Extensions.Options;
using Microsoft.Identity.Client;
using Microsoft.Identity.Client.Broker;

namespace Bravo.Core.PowerBI.Service;

/// <summary>
/// Authenticates the user with the Windows sign-in window or with the system browser.
/// </summary>
/// <remarks>
/// Never call <see cref="IClientApplicationBase.RemoveAsync(IAccount)"/>. Through Windows, it signs the account out of
/// every program that uses the same client ID, and Bravo uses the client ID of Power BI Desktop. To sign out, Bravo
/// only forgets the token cache.
/// </remarks>
internal sealed class ServiceAuthenticator(IOptions<ServiceAuthenticatorOptions> options) : IServiceAuthenticator
{
    // The organization that all personal Microsoft accounts belong to.
    private const string PersonalTenantId = "9188040d-6c67-4c5b-b112-36a304b66dad";

    // Bravo can't tell that the user has closed the browser's tab, so it can't wait forever. Microsoft recommends a few
    // minutes, because the user may have to change their password or confirm the sign-in on another device.
    private static readonly TimeSpan s_browserTimeout = TimeSpan.FromMinutes(5);

    private readonly ServiceAuthenticatorOptions _options = options.Value;

    public async Task<Result<ServiceAuthentication>> AuthenticateSilentlyAsync(
        ServiceAuthenticationRequest request,
        CancellationToken cancellationToken)
    {
        try
        {
            return await AcquireTokenSilentlyAsync(request, cancellationToken);
        }
        catch (MsalUiRequiredException)
        {
            return ServiceErrors.SignInRequired;
        }
        catch (Exception exception) when (IsAuthenticationException(exception))
        {
            // The library reports a canceled token as a cancellation by the user.
            cancellationToken.ThrowIfCancellationRequested();

            return ServiceErrors.AuthenticationFailed(exception);
        }
    }

    public async Task<Result<ServiceAuthentication>> AuthenticateAsync(
        ServiceAuthenticationRequest request,
        CancellationToken cancellationToken)
    {
        try
        {
            string? claims;
            try
            {
                return await AcquireTokenSilentlyAsync(request, cancellationToken);
            }
            catch (MsalException exception) when (!exception.IsRetryable)
            {
                // The organization's additional requirements, such as multifactor authentication.
                claims = (exception as MsalServiceException)?.Claims;
            }

            cancellationToken.ThrowIfCancellationRequested();

            return await AcquireTokenInteractivelyAsync(request, claims, cancellationToken);
        }
        catch (Exception exception) when (IsAuthenticationException(exception))
        {
            cancellationToken.ThrowIfCancellationRequested();

            return ServiceErrors.AuthenticationFailed(exception);
        }
    }

    /// <summary>
    /// Returns the work or school account that has an email address. A personal account can have the same address, but
    /// Power BI refuses it.
    /// </summary>
    internal static IAccount? FindAccount(IEnumerable<IAccount> accounts, string email)
    {
        return accounts.FirstOrDefault(account =>
            string.Equals(account.Username, email, StringComparison.OrdinalIgnoreCase)
            && account.HomeAccountId?.TenantId != PersonalTenantId);
    }

    private static bool IsAuthenticationException(Exception exception)
    {
        // The last one escapes from the library if something else answers for Microsoft, such as a Wi-Fi sign-in page.
        return exception is MsalException or HttpRequestException or JsonException;
    }

    private static ServiceAuthentication CreateAuthentication(
        AuthenticationResult result,
        ServiceCloud cloud,
        TokenCacheData tokenCache)
    {
        var token = new ServiceToken(
            result.AccessToken,
            result.ExpiresOn,
            result.Account.Username,
            result.TenantId,
            cloud);
        var name = result.ClaimsPrincipal.FindFirst("name")?.Value ?? "";

        return new ServiceAuthentication(token, name, tokenCache.Data);
    }

    private static string[] GetScopes(ServiceCloud cloud)
    {
        return [$"{cloud.ResourceId.TrimEnd('/')}/.default"];
    }

    private async Task<ServiceAuthentication> AcquireTokenSilentlyAsync(
        ServiceAuthenticationRequest request,
        CancellationToken cancellationToken)
    {
        var tokenCache = new TokenCacheData(request.TokenCache);
        var application = CreateApplication(request, tokenCache);

        // The list includes the accounts that Windows already knows, so even the first sign-in may not need the user.
        var accounts = await application.GetAccountsAsync(cancellationToken);
        var account = FindAccount(accounts, request.Email);
        // Without an account, this throws MsalUiRequiredException.
        var result = await application.AcquireTokenSilent(GetScopes(request.Cloud), account)
            .WithForceRefresh(request.ForceRefresh)
            .ExecuteAsync(cancellationToken);

        return CreateAuthentication(result, request.Cloud, tokenCache);
    }

    private async Task<Result<ServiceAuthentication>> AcquireTokenInteractivelyAsync(
        ServiceAuthenticationRequest request,
        string? claims,
        CancellationToken cancellationToken)
    {
        // Start with an empty cache. If the user picks another account, the tokens of the previous one must not stay in
        // it.
        var tokenCache = new TokenCacheData([]);
        var application = CreateApplication(request, tokenCache);
        // The Windows sign-in window needs no time limit, because the library knows when the user closes it.
        var usesWindow = !request.UseSystemBrowser && application.IsBrokerAvailable();
        var timeout = usesWindow ? Timeout.InfiniteTimeSpan : s_browserTimeout;
        using var cancellation = cancellationToken.CreateLinkedTokenSource(timeout);

        try
        {
            var result = await application.AcquireTokenInteractive(GetScopes(request.Cloud))
                .WithClaims(claims)
                .WithLoginHint(request.Email)
                .WithPrompt(Prompt.SelectAccount)
                .ExecuteAsync(cancellation.Token);

            return CreateAuthentication(result, request.Cloud, tokenCache);
        }
        catch (Exception exception) when (HasTimedOut(exception))
        {
            return ServiceErrors.SignInTimedOut;
        }

        bool HasTimedOut(Exception exception)
        {
            return exception is MsalException or OperationCanceledException
                && cancellation.IsCancellationRequested
                && !cancellationToken.IsCancellationRequested;
        }
    }

    private PublicClientApplication CreateApplication(ServiceAuthenticationRequest request, TokenCacheData tokenCache)
    {
        var builder = PublicClientApplicationBuilder.Create(request.Cloud.ClientId)
            .WithAuthority(request.Cloud.Authority)
            .WithDefaultRedirectUri()
            .WithParentActivityOrWindow(_options.GetParentWindow);
        if (!request.UseSystemBrowser)
        {
            // Where Windows has no sign-in window, the library opens the system browser by itself.
            builder.WithBroker(new BrokerOptions(BrokerOptions.OperatingSystems.Windows)
            {
                ListOperatingSystemAccounts = true,
            });
        }

        var application = (PublicClientApplication)builder.Build();
        tokenCache.Attach(application.UserTokenCache);

        return application;
    }

    /// <summary>
    /// Holds the content of the library's token cache. The library reads it before each use and returns it after each
    /// change.
    /// </summary>
    private sealed class TokenCacheData(byte[] data)
    {
        public byte[] Data { get; private set; } = data;

        public void Attach(ITokenCache tokenCache)
        {
            tokenCache.SetBeforeAccess(args => args.TokenCache.DeserializeMsalV3(Data));
            tokenCache.SetAfterAccess(args =>
            {
                if (args.HasStateChanged)
                {
                    Data = args.TokenCache.SerializeMsalV3();
                }
            });
        }
    }
}
