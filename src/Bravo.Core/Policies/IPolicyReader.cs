namespace Bravo.Core.Policies;

internal interface IPolicyReader
{
    Result<ApplicationPolicies> Read();
}
