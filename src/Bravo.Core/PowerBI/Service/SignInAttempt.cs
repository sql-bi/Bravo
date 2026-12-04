using System;

namespace Bravo.Core.PowerBI.Service;

/// <summary>
/// The result of one sign-in attempt with one <see cref="SignInMethod"/>.
/// </summary>
public sealed record SignInAttempt
{
    private SignInAttempt(SignInOutcome outcome)
    {
        Outcome = outcome;
    }

    /// <summary>
    /// The user closed the sign-in window without signing in.
    /// </summary>
    public static SignInAttempt Canceled { get; } = new(SignInOutcome.Canceled);

    public SignInOutcome Outcome { get; }

    /// <summary>
    /// The account's credential, if the attempt succeeded.
    /// </summary>
    public IServiceCredential? Credential { get; private init; }

    /// <summary>
    /// The account, if the attempt succeeded.
    /// </summary>
    public SignedInAccount? Account { get; private init; }

    /// <summary>
    /// The claims from a Microsoft Entra ID claims challenge, to pass to the interactive sign-in. Set only with
    /// <see cref="SignInOutcome.InteractionRequired"/>.
    /// </summary>
    public string? Claims { get; private init; }

    /// <summary>
    /// An English sentence that describes the broker failure and contains no account data. It becomes the error
    /// message when no other method is left.
    /// </summary>
    public string? FailureDetail { get; private init; }

    public static SignInAttempt Succeeded(IServiceCredential credential, SignedInAccount account)
    {
        ArgumentNullException.ThrowIfNull(credential);
        ArgumentNullException.ThrowIfNull(account);

        return new SignInAttempt(SignInOutcome.Succeeded) { Credential = credential, Account = account };
    }

    public static SignInAttempt InteractionRequired(string? claims)
    {
        return new SignInAttempt(SignInOutcome.InteractionRequired) { Claims = claims };
    }

    public static SignInAttempt BrokerFailed(string failureDetail)
    {
        ArgumentException.ThrowIfNullOrEmpty(failureDetail);

        return new SignInAttempt(SignInOutcome.BrokerFailed) { FailureDetail = failureDetail };
    }
}
