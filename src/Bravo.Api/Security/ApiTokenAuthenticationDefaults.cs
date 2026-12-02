namespace Bravo.Api.Security;

internal static class ApiTokenAuthenticationDefaults
{
    // An authorization policy names the schemes that it accepts, so a token for another client is a second scheme,
    // accepted only by the policies that name it.
    /// <summary>
    /// The authentication scheme of the web UI token.
    /// </summary>
    public const string AuthenticationScheme = "ApiToken";
}
