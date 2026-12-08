using Bravo.Core.PowerBIService;

namespace Bravo.Api.PowerBIService;

/// <summary>
/// The account that is signed in to the Power BI service.
/// </summary>
public sealed record SignedInAccountDetails
{
    /// <summary>
    /// The ID of the account in Microsoft Entra ID, which doesn't change when the user principal name changes.
    /// </summary>
    public required string Id { get; init; }

    /// <summary>
    /// The user principal name of the account, such as <c>user@contoso.com</c>. It differs from the <c>email</c> of
    /// the request if the user chose another account in the sign-in window.
    /// </summary>
    public required string UserPrincipalName { get; init; }

    /// <summary>
    /// The display name of the user, such as <c>Ada Lovelace</c>. It's omitted if Microsoft Entra ID returns none.
    /// </summary>
    public string? DisplayName { get; init; }

    internal static SignedInAccountDetails FromAccount(SignedInAccount account)
    {
        return new SignedInAccountDetails
        {
            Id = account.Id,
            UserPrincipalName = account.UserPrincipalName,
            DisplayName = account.DisplayName,
        };
    }
}
