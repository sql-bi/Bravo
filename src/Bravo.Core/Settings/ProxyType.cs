namespace Bravo.Core.Settings;

// The OpenAPI document doesn't include enum member summaries, so the summary below describes each value.
/// <summary>
/// The proxy that the application's HTTP connections use. <c>None</c>: no proxy, even if Windows is configured
/// to use one. <c>System</c>: the proxy that Windows is configured to use. <c>Custom</c>: the proxy server in
/// the <c>address</c> proxy option, with the <c>bypassOnLocal</c> and <c>bypassList</c> rules.
/// </summary>
public enum ProxyType
{
    // The settings file stores the number, so the numbers must never change.
    None = 0,
    System = 1,
    Custom = 2,
}
