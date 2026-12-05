namespace Bravo.Api.Network;

/// <summary>
/// The result of prompting the user for the proxy credentials.
/// </summary>
public sealed record ProxyCredentialsPromptResult
{
    /// <summary>
    /// <see langword="true"/> if the user entered credentials. The host stored them in Windows Credential
    /// Manager and uses them the next time a proxy server requests authentication. <see langword="false"/> if
    /// the user canceled the prompt or the application has no window to show it in. The stored credentials, if
    /// any, are then unchanged.
    /// </summary>
    public required bool Entered { get; init; }
}
