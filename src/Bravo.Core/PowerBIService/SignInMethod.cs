namespace Bravo.Core.PowerBIService;

/// <summary>
/// Specifies how an account signs in to Microsoft Entra ID when the sign-in needs a window.
/// </summary>
public enum SignInMethod
{
    /// <summary>
    /// The Windows broker (Web Account Manager). If the broker fails, the sign-in continues once in the system
    /// browser.
    /// </summary>
    Broker,

    /// <summary>
    /// The system browser only.
    /// </summary>
    SystemBrowser,
}
