using System.Text.Json.Serialization;

namespace Bravo.Platform.Windows.PowerBI.Service.Contracts;

/// <summary>
/// The response that locates the Power BI cluster serving the signed-in account's tenant.
/// </summary>
internal sealed record TenantCluster
{
    [JsonPropertyName("FixedClusterUri")]
    public string? FixedClusterUri { get; init; }
}
