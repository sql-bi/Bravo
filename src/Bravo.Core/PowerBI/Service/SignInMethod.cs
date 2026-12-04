namespace Bravo.Core.PowerBI.Service;

/// <summary>
/// How the user signs in to Microsoft Entra ID.
/// </summary>
public enum SignInMethod
{
    // Members start at 1 so that default(SignInMethod), the value of an unassigned field, isn't a valid method.

    /// <summary>
    /// The Windows authentication broker (Web Account Manager), which lists the accounts known to Windows.
    /// </summary>
    Broker = 1,

    /// <summary>
    /// The Microsoft Entra ID sign-in page in the user's default browser.
    /// </summary>
    SystemBrowser = 2,
}
