namespace Bravo.Core.Policies;

/// <summary>
/// An implementation of <see cref="IPolicyReader"/> that finds no policies. Use it on Linux, in tests, and wherever the
/// computer's policies must be ignored.
/// </summary>
internal sealed class NullPolicyReader : IPolicyReader
{
    public Result<ApplicationPolicies> Read()
    {
        return ApplicationPolicies.None;
    }
}
