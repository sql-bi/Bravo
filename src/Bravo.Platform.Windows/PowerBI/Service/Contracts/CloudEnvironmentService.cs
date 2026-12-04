using System.Text.Json.Serialization;

namespace Bravo.Platform.Windows.PowerBI.Service.Contracts;

/// <summary>
/// A service of a <see cref="CloudEnvironment"/>, such as Microsoft Entra ID (<c>aad</c>) or the Power BI
/// service (<c>powerbi-backend</c>).
/// </summary>
internal sealed record CloudEnvironmentService
{
    [JsonPropertyName("name")]
    public string? Name { get; init; }

    [JsonPropertyName("endpoint")]
    public string? Endpoint { get; init; }

    [JsonPropertyName("resourceId")]
    public string? ResourceId { get; init; }
}
