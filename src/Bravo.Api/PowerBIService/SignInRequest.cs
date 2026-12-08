using System.ComponentModel.DataAnnotations;

namespace Bravo.Api.PowerBIService;

/// <summary>
/// A request to sign an account in to the Power BI service.
/// </summary>
public sealed record SignInRequest
{
    /// <summary>
    /// The email address of the account, such as <c>user@contoso.com</c>. The sign-in window suggests this account,
    /// but the user can choose another one.
    /// </summary>
    [EmailAddress]
    [StringLength(320, MinimumLength = 3)]
    public required string Email { get; init; }

    /// <summary>
    /// The <c>name</c> of one of the account's environments, as <c>DiscoverServiceEnvironments</c> returns it, such
    /// as <c>GlobalCloud</c>.
    /// </summary>
    [StringLength(100, MinimumLength = 1)]
    public required string EnvironmentName { get; init; }
}
