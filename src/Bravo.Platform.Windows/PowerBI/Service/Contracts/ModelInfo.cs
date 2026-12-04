using System;
using System.Text.Json.Serialization;

namespace Bravo.Platform.Windows.PowerBI.Service.Contracts;

/// <summary>
/// The semantic model of a <see cref="SharedModel"/>.
/// </summary>
internal sealed record ModelInfo
{
    [JsonPropertyName("displayName")]
    public string? DisplayName { get; init; }

    /// <summary>
    /// The ID that the service assigns to the model, which is also its database name on the XMLA endpoint.
    /// </summary>
    [JsonPropertyName("dbName")]
    public string? DbName { get; init; }

    [JsonPropertyName("resourceName")]
    public string? ResourceName { get; init; }

    /// <summary>
    /// The connection string of the external Analysis Services server, for a model with a live connection.
    /// </summary>
    [JsonPropertyName("onPremModelConnectionString")]
    public string? OnPremModelConnectionString { get; init; }

    [JsonPropertyName("pushDataVersion")]
    public long? PushDataVersion { get; init; }

    [JsonPropertyName("creatorUser")]
    public UserInfo? CreatorUser { get; init; }

    /// <summary>
    /// Whether the model receives its data through the REST API.
    /// </summary>
    public bool IsPushModel => PushDataVersion is not (null or 0);

    public bool IsExcelWorkbook => string.Equals(ResourceName, "ExcelModelResource", StringComparison.OrdinalIgnoreCase);
}
