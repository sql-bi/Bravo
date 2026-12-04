using Bravo.Core.PowerBI.Service;

namespace Bravo.Api.PowerBI.Service;

/// <summary>
/// The account signed in to the Power BI service.
/// </summary>
public sealed record SignedInAccountDetails
{
    /// <summary>
    /// The account ID in Microsoft Entra ID. It doesn't change when the user principal name changes.
    /// </summary>
    public required string Id { get; init; }

    /// <summary>
    /// The user principal name of the signed-in account, such as <c>user@contoso.com</c>. It differs from the
    /// <c>email</c> in the request if the user picked another account in the sign-in window.
    /// </summary>
    public required string UserPrincipalName { get; init; }

    /// <summary>
    /// The user's display name, such as <c>Ada Lovelace</c>. Omitted if Microsoft Entra ID returns none.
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
