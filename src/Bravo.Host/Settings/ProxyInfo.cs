using System.Text.Json.Serialization;
using Bravo.Core.Settings;

namespace Bravo.Host.Settings;

[method: JsonConstructor]
internal sealed record ProxyInfo(
    ProxyType Type,
    bool UseDefaultCredentials,
    bool BypassOnLocal,
    string? Address = null,
    string? BypassList = null)
{
    public ProxyInfo(ProxySettings proxy)
        : this(proxy.Type, proxy.UseDefaultCredentials, proxy.BypassOnLocal, proxy.Address, proxy.BypassList)
    {
    }

    public ProxySettings ToProxySettings()
    {
        return new ProxySettings
        {
            Type = Type,
            UseDefaultCredentials = UseDefaultCredentials,
            Address = Address,
            BypassOnLocal = BypassOnLocal,
            BypassList = BypassList,
        };
    }
}
