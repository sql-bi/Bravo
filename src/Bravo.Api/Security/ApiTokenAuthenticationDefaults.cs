namespace Bravo.Api.Security;

internal static class ApiTokenAuthenticationDefaults
{
    // The authentication scheme of the web UI token. An authorization policy names the schemes that it accepts, so
    // a token for another client is a second scheme, accepted only by the policies that name it.
    public const string AuthenticationScheme = "ApiToken";
}
