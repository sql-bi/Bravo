using Bravo.Core.PowerBIService;

namespace Bravo.Api.PowerBIService;

/// <summary>
/// The result of a sign-in to the Power BI service.
/// </summary>
public sealed record SignInResult
{
    /// <summary>
    /// The account that is now signed in. It's omitted if no account signed in and nothing failed: the user closed
    /// the sign-in window, or a silent sign-in needs user interaction.
    /// </summary>
    public SignedInAccountDetails? Account { get; init; }

    internal static SignInResult FromProfile(PowerBIProfile? profile)
    {
        return new SignInResult { Account = profile is null ? null : SignedInAccountDetails.FromAccount(profile.Account) };
    }
}
