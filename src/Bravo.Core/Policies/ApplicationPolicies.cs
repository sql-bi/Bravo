namespace Bravo.Core.Policies;

// To add a policy, add a property here and to PolicyDetails, and read it in RegistryPolicyReader. A policy that
// administrators configure in the Group Policy editor also needs an entry in policies/bravo.admx and its strings
// in policies/en-US/bravo.adml.
/// <summary>
/// The policies that an administrator configured for the application. They're read once, at startup.
/// </summary>
/// <remarks>
/// A property that is <see langword="null"/> is a policy that isn't configured, so the user setting applies. A
/// configured policy takes precedence over the user setting wherever the setting is used, and the setting is
/// then managed. A policy is never written to the user settings.
/// </remarks>
public sealed record ApplicationPolicies
{
    /// <summary>
    /// Gets an instance in which no policy is configured.
    /// </summary>
    public static ApplicationPolicies None { get; } = new();

    public bool? TelemetryEnabled { get; init; }

    public bool? UpdateCheckEnabled { get; init; }

    public bool? UseSystemBrowserForAuthentication { get; init; }

    public bool? BuiltInTemplatesEnabled { get; init; }

    public bool? CustomTemplatesEnabled { get; init; }

    /// <summary>
    /// Gets the directory that contains the organization's date templates, exactly as the administrator
    /// entered it. Environment variables in it aren't expanded.
    /// </summary>
    public string? CustomTemplatesOrganizationRepositoryPath { get; init; }
}
