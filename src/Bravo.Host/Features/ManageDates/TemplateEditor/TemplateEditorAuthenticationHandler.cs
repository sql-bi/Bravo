using System;
using System.Security.Claims;
using System.Security.Cryptography;
using System.Text;
using System.Text.Encodings.Web;
using System.Threading.Tasks;
using Bravo.Core.Features.ManageDates;
using Microsoft.AspNetCore.Authentication;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace Bravo.Host.Features.ManageDates.TemplateEditor;

/// <summary>
/// Authenticates the Visual Studio Code extension with a key of its own. That key is saved in a workspace file, which
/// other people may be able to read, so it must not be the API key. The extension sends it in the
/// <c>Authorization</c> header on its own, without a scheme such as Bearer.
/// </summary>
internal sealed class TemplateEditorAuthenticationHandler(
    IOptionsMonitor<AuthenticationSchemeOptions> options,
    ILoggerFactory loggerFactory,
    UrlEncoder encoder,
    TemplateEditorConnection connection)
    : AuthenticationHandler<AuthenticationSchemeOptions>(options, loggerFactory, encoder)
{
    public const string SchemeName = "TemplateEditor";

    private readonly string _key = connection.Token;

    protected override Task<AuthenticateResult> HandleAuthenticateAsync()
    {
        return Task.FromResult(Authenticate());
    }

    private AuthenticateResult Authenticate()
    {
        var hasKey = CryptographicOperations.FixedTimeEquals(
            Encoding.UTF8.GetBytes(Request.Headers.Authorization.ToString()),
            Encoding.UTF8.GetBytes(_key));
        if (!hasKey)
        {
            return AuthenticateResult.Fail("Invalid key.");
        }

        var identity = new ClaimsIdentity(Scheme.Name);
        var ticket = new AuthenticationTicket(new ClaimsPrincipal(identity), Scheme.Name);

        return AuthenticateResult.Success(ticket);
    }
}
