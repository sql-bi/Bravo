using Bravo.Core.Policies;

namespace Bravo.Api.Policies;

// The policy for a user option has the same property name as that option in UserOptions. The web UI finds the
// policy for an option by the option's name, so it wouldn't lock an option whose policy had a different name.
/// <summary>
/// The policies that an administrator configured for the application, as read at startup. If a member is
/// omitted, the policy isn't configured and the user option applies. Otherwise, the member is the option's
/// effective value, and the user can't change it.
/// </summary>
public sealed record PolicyDetails
{
    /// <summary>
    /// The policy for the <c>telemetryEnabled</c> user option.
    /// </summary>
    public bool? TelemetryEnabled { get; init; }

    /// <summary>
    /// The policy for the <c>updateCheckEnabled</c> user option. If <see langword="false"/>, the host doesn't
    /// contact the update feed, and <c>GET /releases/latest</c> returns the <c>UpdateCheckDisabled</c> error.
    /// </summary>
    public bool? UpdateCheckEnabled { get; init; }

    /// <summary>
    /// The policy for the <c>useSystemBrowserForAuthentication</c> user option.
    /// </summary>
    public bool? UseSystemBrowserForAuthentication { get; init; }

    /// <summary>
    /// The policy that enables or disables the built-in date templates. No user option has this name.
    /// </summary>
    public bool? BuiltInTemplatesEnabled { get; init; }

    /// <summary>
    /// The policy for the <c>customTemplatesEnabled</c> user option.
    /// </summary>
    public bool? CustomTemplatesEnabled { get; init; }

    /// <summary>
    /// The directory that contains the organization's date templates, exactly as the administrator entered it.
    /// The host doesn't expand environment variables in it.
    /// </summary>
    public string? CustomTemplatesOrganizationRepositoryPath { get; init; }

    internal static PolicyDetails FromPolicies(ApplicationPolicies policies)
    {
        return new PolicyDetails
        {
            TelemetryEnabled = policies.TelemetryEnabled,
            UpdateCheckEnabled = policies.UpdateCheckEnabled,
            UseSystemBrowserForAuthentication = policies.UseSystemBrowserForAuthentication,
            BuiltInTemplatesEnabled = policies.BuiltInTemplatesEnabled,
            CustomTemplatesEnabled = policies.CustomTemplatesEnabled,
            CustomTemplatesOrganizationRepositoryPath = policies.CustomTemplatesOrganizationRepositoryPath,
        };
    }
}
