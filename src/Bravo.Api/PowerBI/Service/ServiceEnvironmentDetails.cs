using Bravo.Core.PowerBI.Service;

namespace Bravo.Api.PowerBI.Service;

/// <summary>
/// A Power BI cloud environment that an account belongs to, such as the commercial cloud or a US Government
/// cloud.
/// </summary>
public sealed record ServiceEnvironmentDetails
{
    /// <summary>
    /// The environment name, such as <c>GlobalCloud</c>. A sign-in request identifies the environment by this
    /// name.
    /// </summary>
    public required string Name { get; init; }

    /// <summary>
    /// The display text for a user who chooses between environments, such as <c>Power BI for US Government</c>.
    /// </summary>
    public required string Description { get; init; }

    internal static ServiceEnvironmentDetails FromEnvironment(ServiceEnvironment environment)
    {
        // The authority, client ID, and addresses stay in the host. The web UI doesn't need them: a sign-in
        // request identifies the environment by name.
        return new ServiceEnvironmentDetails { Name = environment.Name, Description = environment.Description };
    }
}
