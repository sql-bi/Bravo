using System.Text.Json.Serialization;

namespace Bravo.Platform.Windows.PowerBI.Service.Contracts;

/// <summary>
/// An application registered in a <see cref="CloudEnvironment"/>, such as Power BI Desktop
/// (<c>powerbi-desktop</c>).
/// </summary>
internal sealed record CloudEnvironmentClient
{
    [JsonPropertyName("name")]
    public string? Name { get; init; }

    [JsonPropertyName("appId")]
    public string? AppId { get; init; }
}
