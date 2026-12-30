using System;
using System.Text.Json.Serialization;

namespace Bravo.Core.PowerBI.Service;

/// <summary>
/// Represents a cloud of the Power BI service, such as the commercial one or the one of the US government.
/// </summary>
/// <param name="Name">The name by which the service identifies the cloud.</param>
/// <param name="Authority">
/// The address of the sign-in service, which only accepts work and school accounts.
/// </param>
/// <param name="ClientId">The application that Bravo signs in as, which is Power BI Desktop.</param>
/// <param name="BackendAddress">The address of the service.</param>
/// <param name="ResourceId">The resource that a token must be valid for.</param>
internal sealed record ServiceCloud(
    string Name,
    Uri Authority,
    string ClientId,
    Uri BackendAddress,
    string ResourceId)
{
    [JsonIgnore]
    public string Description => Name switch
    {
        "GlobalCloud" => "Power BI",
        "ChinaCloud" => "Power BI operated by 21Vianet in China",
        "USGovCloud" => "Power BI for US Government",
        "USGovDoDL4Cloud" => "Power BI for US Government (L4)",
        "USGovDoDL5Cloud" => "Power BI for US Government (L5)",
        _ => Name,
    };
}
