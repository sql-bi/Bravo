using Bravo.Core.PowerBIService;

namespace Bravo.Api.PowerBIService;

/// <summary>
/// A Power BI cloud environment that an account belongs to, such as the commercial cloud or a US Government cloud.
/// </summary>
public sealed record ServiceEnvironmentDetails
{
    /// <summary>
    /// The name of the environment, such as <c>GlobalCloud</c>, which identifies it in a sign-in request.
    /// </summary>
    public required string Name { get; init; }

    /// <summary>
    /// The text for a user who chooses between environments, such as <c>Power BI for US Government</c>.
    /// </summary>
    public required string Description { get; init; }

    internal static ServiceEnvironmentDetails FromEnvironment(PowerBIEnvironment environment)
    {
        // The authority, the client ID, and the addresses stay in the host. A sign-in request identifies the
        // environment by its name only.
        return new ServiceEnvironmentDetails { Name = environment.Name, Description = environment.Description };
    }
}
