using Bravo.Core.PowerBI.Service;

namespace Bravo.Host.PowerBI.Service;

/// <summary>
/// Represents a cloud that the user can choose. It has no addresses, because the page must not decide where Bravo sends
/// a token.
/// </summary>
internal sealed record ServiceCloudInfo(string Name, string Description)
{
    public ServiceCloudInfo(ServiceCloud cloud)
        : this(cloud.Name, cloud.Description)
    {
    }
}
