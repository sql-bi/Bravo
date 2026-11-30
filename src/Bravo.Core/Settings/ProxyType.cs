namespace Bravo.Core.Settings;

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
