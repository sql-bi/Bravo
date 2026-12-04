namespace Bravo.Core.PowerBI.Service;

/// <summary>
/// The outcome of one sign-in attempt with one <see cref="SignInMethod"/>.
/// </summary>
public enum SignInOutcome
{
    // Members start at 1 so that default(SignInOutcome), the value of an unassigned field, isn't a valid outcome.

    /// <summary>
    /// The account is signed in.
    /// </summary>
    Succeeded = 1,

    /// <summary>
    /// The account can't sign in silently: the user must enter credentials or satisfy an organization policy.
    /// </summary>
    InteractionRequired = 2,

    /// <summary>
    /// The user closed the sign-in window without signing in.
    /// </summary>
    Canceled = 3,

    /// <summary>
    /// The Windows broker failed before Microsoft Entra ID responded. Another method may still succeed.
    /// </summary>
    BrokerFailed = 4,
}
