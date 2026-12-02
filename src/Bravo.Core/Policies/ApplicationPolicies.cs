namespace Bravo.Core.Policies;

// To add a policy, add a property here and to PolicyDetails, and read it in RegistryPolicyReader. A policy that
// administrators configure with the Group Policy editor also needs an entry in policies/bravo.admx and its
// strings in policies/en-US/bravo.adml.
/// <summary>
/// The policies that an administrator configured for the application, read once at startup.
/// </summary>
/// <remarks>
/// A <see langword="null"/> property is a policy that is not configured: the user setting applies. A configured
/// policy overrides the user setting wherever the setting is used. It is never written to the user settings.
/// </remarks>
public sealed record ApplicationPolicies
{
    /// <summary>
    /// No policy is configured.
    /// </summary>
    /// <remarks>
    /// A development build gets this value unless a policy key is passed on its command line.
    /// </remarks>
    public static ApplicationPolicies None { get; } = new();

    public bool? TelemetryEnabled { get; init; }

    public bool? UpdateCheckEnabled { get; init; }

    public bool? UseSystemBrowserForAuthentication { get; init; }

    public bool? BuiltInTemplatesEnabled { get; init; }

    public bool? CustomTemplatesEnabled { get; init; }

    /// <summary>
    /// The folder of the organization's templates, exactly as the administrator entered it: environment
    /// variables are not expanded.
    /// </summary>
    public string? CustomTemplatesOrganizationRepositoryPath { get; init; }
}
