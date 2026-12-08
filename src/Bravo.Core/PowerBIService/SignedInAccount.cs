namespace Bravo.Core.PowerBIService;

/// <summary>
/// Represents an account that is signed in to Microsoft Entra ID for the Power BI service.
/// </summary>
public sealed record SignedInAccount
{
    /// <summary>
    /// Gets the account ID in Microsoft Entra ID, which doesn't change when the user principal name changes.
    /// </summary>
    public required string Id { get; init; }

    /// <summary>
    /// Gets the user principal name of the account. It differs from the email address that the sign-in suggested
    /// if the user chose another account in the sign-in window.
    /// </summary>
    public required string UserPrincipalName { get; init; }

    /// <summary>
    /// Gets the display name of the user, or <see langword="null"/> if Microsoft Entra ID returned none.
    /// </summary>
    public string? DisplayName { get; init; }
}
