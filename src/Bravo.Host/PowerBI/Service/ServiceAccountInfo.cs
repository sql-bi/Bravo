using System.Linq;
using Bravo.Core.PowerBI.Service;

namespace Bravo.Host.PowerBI.Service;

/// <summary>
/// Represents the user's Power BI account. If the user isn't signed in, it's the account that Bravo remembers. Don't
/// rename <paramref name="Email"/> and <paramref name="Username"/>: the web UI finds them by name to mask them in the
/// text that the user copies.
/// </summary>
internal sealed record ServiceAccountInfo(
    string Email,
    string Username,
    string CloudName,
    ServiceCloudInfo[] Clouds,
    bool IsSignedIn)
{
    public ServiceAccountInfo(ServiceSession session)
        : this(
            session.Account.Email,
            session.Account.Name,
            session.Account.Cloud.Name,
            [.. session.Account.Clouds.Select(cloud => new ServiceCloudInfo(cloud))],
            session.IsSignedIn)
    {
    }
}
