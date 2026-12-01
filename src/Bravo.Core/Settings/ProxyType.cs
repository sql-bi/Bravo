namespace Bravo.Core.Settings;

// The OpenAPI document has the summary of an enum type but not the summaries of its members, so the summary of the
// type describes each value.
/// <summary>
/// Which proxy the HTTP connections of the application use. <c>None</c>: no proxy, even if the system is
/// configured with one. <c>System</c>: the proxy that the system is configured with. <c>Custom</c>: the proxy
/// server of the <c>address</c> proxy option, with the <c>bypassOnLocal</c> and <c>bypassList</c> rules.
/// </summary>
public enum ProxyType
{
    /// <summary>
    /// No proxy, even if the system is configured with one.
    /// </summary>
    None,

    /// <summary>
    /// The proxy that the system is configured with.
    /// </summary>
    System,

    /// <summary>
    /// The proxy server at <see cref="ProxySettings.Address"/>, with the bypass rules of the other proxy
    /// settings.
    /// </summary>
    Custom,
}
