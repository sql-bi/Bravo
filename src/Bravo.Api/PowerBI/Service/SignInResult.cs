using Bravo.Core.PowerBI.Service;

namespace Bravo.Api.PowerBI.Service;

/// <summary>
/// The result of a sign-in to the Power BI service.
/// </summary>
public sealed record SignInResult
{
    /// <summary>
    /// The account that is now signed in. Omitted if nobody signed in and nothing failed: the user closed the
    /// sign-in window, or a silent sign-in requires user interaction.
    /// </summary>
    public SignedInAccountDetails? Account { get; init; }

    internal static SignInResult FromAccount(SignedInAccount? account)
    {
        return new SignInResult { Account = account is null ? null : SignedInAccountDetails.FromAccount(account) };
    }
}
