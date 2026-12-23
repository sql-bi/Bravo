namespace Bravo.Core.Policies;

/// <summary>
/// The group policies that the user's organization set for Bravo. <see langword="null"/> means that a policy isn't set.
/// </summary>
internal sealed record ApplicationPolicies
{
    /// <summary>
    /// No policy is set, so the user decides about every option.
    /// </summary>
    public static ApplicationPolicies None { get; } = new();

    public bool? TelemetryEnabled { get; init; }

    /// <summary>
    /// <see langword="false"/> prevents every check for updates. The user's setting turns off only the automatic one.
    /// </summary>
    public bool? UpdateCheckEnabled { get; init; }

    public bool? UseSystemBrowserForAuthentication { get; init; }

    public bool? CustomTemplatesEnabled { get; init; }
}
