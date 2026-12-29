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

    public bool? CustomTemplatesEnabled { get; init; }
}
