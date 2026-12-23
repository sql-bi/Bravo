using Bravo.Core;
using Bravo.Core.Policies;

namespace Bravo.Tests.Shared;

internal sealed class FakePolicyReader(Result<ApplicationPolicies, PolicyException> result) : IPolicyReader
{
    private readonly Result<ApplicationPolicies, PolicyException> _result = result;

    public int ReadCount { get; private set; }

    /// <summary>
    /// Creates a reader that finds every policy set to the same value.
    /// </summary>
    public static FakePolicyReader WithAllPolicies(bool value)
    {
        return new(new ApplicationPolicies
        {
            TelemetryEnabled = value,
            UpdateCheckEnabled = value,
            UseSystemBrowserForAuthentication = value,
            CustomTemplatesEnabled = value,
        });
    }

    public Result<ApplicationPolicies, PolicyException> Read()
    {
        ReadCount++;

        return _result;
    }
}
