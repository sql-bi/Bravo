namespace Bravo.Core.PowerBI.Service;

/// <summary>
/// The account signed in to the Power BI service.
/// </summary>
public sealed record SignedInAccount
{
    /// <summary>
    /// The account ID in Microsoft Entra ID. It doesn't change when the user principal name changes.
    /// </summary>
    public required string Id { get; init; }

    /// <summary>
    /// The user principal name of the signed-in account. It differs from the requested email address if the user
    /// picked another account in the sign-in window.
    /// </summary>
    public required string UserPrincipalName { get; init; }

    /// <summary>
    /// The user's display name, or <see langword="null"/> if Microsoft Entra ID returned none.
    /// </summary>
    public string? DisplayName { get; init; }
}
