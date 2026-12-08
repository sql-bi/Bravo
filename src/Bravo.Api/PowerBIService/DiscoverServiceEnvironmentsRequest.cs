using System.ComponentModel.DataAnnotations;

namespace Bravo.Api.PowerBIService;

/// <summary>
/// A request for the Power BI environments of an account.
/// </summary>
public sealed record DiscoverServiceEnvironmentsRequest
{
    /// <summary>
    /// The email address of the account, such as <c>user@contoso.com</c>.
    /// </summary>
    [EmailAddress]
    [StringLength(320, MinimumLength = 3)]
    public required string Email { get; init; }
}
