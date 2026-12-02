using System;
using System.Net.Http.Headers;
using System.Security.Claims;
using System.Text.Encodings.Web;
using System.Threading.Tasks;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace Bravo.Api.Security;

/// <summary>
/// Authenticates a request whose <c>Authorization</c> header is <c>Bearer</c> followed by the
/// <see cref="ApiToken"/> of this process.
/// </summary>
/// <remarks>
/// The scheme name <c>Bearer</c> is matched without regard to case.
/// </remarks>
internal sealed class ApiTokenAuthenticationHandler(
    IOptionsMonitor<AuthenticationSchemeOptions> options,
    ILoggerFactory logger,
    UrlEncoder encoder,
    ApiToken token)
    : AuthenticationHandler<AuthenticationSchemeOptions>(options, logger, encoder)
{
    private const string HeaderScheme = "Bearer";

    private readonly ApiToken _token = token;

    protected override Task<AuthenticateResult> HandleAuthenticateAsync()
    {
        if (!AuthenticationHeaderValue.TryParse(Request.Headers.Authorization, out var header)
            || !string.Equals(header.Scheme, HeaderScheme, StringComparison.OrdinalIgnoreCase))
        {
            return Task.FromResult(AuthenticateResult.NoResult());
        }

        if (!_token.Matches(header.Parameter))
        {
            // ASP.NET Core passes this failure message to the logger: it must not contain the value that the
            // request sent.
            return Task.FromResult(AuthenticateResult.Fail("The token is not the one of this process."));
        }

        var identity = new ClaimsIdentity(Scheme.Name);
        var ticket = new AuthenticationTicket(new ClaimsPrincipal(identity), Scheme.Name);

        return Task.FromResult(AuthenticateResult.Success(ticket));
    }

    protected override Task HandleChallengeAsync(AuthenticationProperties properties)
    {
        Response.StatusCode = StatusCodes.Status401Unauthorized;
        Response.Headers.WWWAuthenticate = HeaderScheme;

        return Task.CompletedTask;
    }
}
