namespace Bravo.Core.Policies;

/// <summary>
/// Finds no policies. Use it where the computer's policies don't exist or must be ignored, such as on Linux and in
/// tests.
/// </summary>
internal sealed class NullPolicyReader : IPolicyReader
{
    public Result<ApplicationPolicies, PolicyException> Read()
    {
        return ApplicationPolicies.None;
    }
}
