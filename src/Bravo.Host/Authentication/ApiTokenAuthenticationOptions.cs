using System.Buffers.Text;
using System.Security.Cryptography;
using Microsoft.AspNetCore.Authentication;

namespace Bravo.Host.Authentication;

internal sealed class ApiTokenAuthenticationOptions : AuthenticationSchemeOptions
{
    /// <summary>
    /// The token that the API requires. It is generated once per application instance and is not persisted.
    /// </summary>
    public string Token { get; } = Base64Url.EncodeToString(RandomNumberGenerator.GetBytes(32));
}
