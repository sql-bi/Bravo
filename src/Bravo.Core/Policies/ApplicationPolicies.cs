using System;

namespace Bravo.Core.Policies;

/// <summary>
/// Represents the group policies that an organization sets for Bravo. A value is <see langword="null"/> if its policy
/// isn't set.
/// </summary>
internal sealed record ApplicationPolicies
{
    public static ApplicationPolicies None { get; } = new();

    public bool? TelemetryEnabled { get; init; }

    /// <summary>
    /// Gets the policy for update checks. <see langword="false"/> prevents every check, while the user's setting turns
    /// off only the automatic one.
    /// </summary>
    public bool? UpdateCheckEnabled { get; init; }

    public bool? UseSystemBrowserForAuthentication { get; init; }

    /// <summary>
    /// Gets the policy for the date templates that come with Bravo. <see langword="false"/> hides them.
    /// </summary>
    public bool? BuiltInTemplatesEnabled { get; init; }

    /// <summary>
    /// Gets the policy for the user's own date templates. The organization's are always available.
    /// </summary>
    public bool? CustomTemplatesEnabled { get; init; }

    /// <summary>
    /// Gets the folder with the organization's date templates, which is usually on the network.
    /// </summary>
    public string? CustomTemplatesOrganizationRepositoryPath { get; init; }

    /// <summary>
    /// Gets the address to ask for the clouds of a Power BI account, or the error if the computer's setting can't be
    /// used. It isn't a policy of Bravo's own. Organizations set it for Power BI Desktop, mostly in government clouds.
    /// </summary>
    public Result<Uri>? PowerBIDiscoveryAddress { get; init; }
}
