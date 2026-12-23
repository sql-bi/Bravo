namespace Bravo.Core.Policies;

/// <summary>
/// Reads the group policies from the operating system.
/// </summary>
internal interface IPolicyReader
{
    Result<ApplicationPolicies, PolicyException> Read();
}
