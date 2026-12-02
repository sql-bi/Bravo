namespace Bravo.Api.Network;

// Public, like every type that the API sends or receives: validation and the OpenAPI descriptions are generated
// only for public types.
/// <summary>
/// The result of the Windows credential dialog that asks the user for the proxy credentials.
/// </summary>
public sealed record ProxyCredentialsPromptResult
{
    /// <summary>
    /// <see langword="true"/> if the user entered credentials: the host stored them in the Windows Credential
    /// Manager and uses them from the next authentication challenge of a proxy server. <see langword="false"/> if
    /// the user cancelled the dialog or the application has no window to show it in: the stored credentials, if
    /// any, are unchanged.
    /// </summary>
    public required bool Entered { get; init; }
}
