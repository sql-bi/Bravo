using System;
using System.Text.Json.Serialization;

namespace Bravo.Platform.Windows.PowerBI.Service.Contracts;

/// <summary>
/// A workspace in the list of the workspaces that the signed-in account can access.
/// </summary>
internal sealed record Workspace
{
    [JsonPropertyName("id")]
    public string? Id { get; init; }

    [JsonPropertyName("name")]
    public string? Name { get; init; }

    /// <summary>
    /// The kind of workspace, such as <c>User</c>, <c>Group</c> or <c>Folder</c>.
    /// </summary>
    [JsonPropertyName("type")]
    public string? Type { get; init; }

    /// <summary>
    /// The kind of capacity that hosts the workspace: <c>Premium</c> or <c>Shared</c>.
    /// </summary>
    [JsonPropertyName("capacitySku")]
    public string? CapacitySku { get; init; }

    [JsonPropertyName("isSharedOnPremium")]
    public bool? IsSharedOnPremium { get; init; }

    /// <summary>
    /// Whether this is the account's personal workspace ("My workspace"), which the service lists as a
    /// workspace of type <c>User</c> with no name.
    /// </summary>
    public bool IsPersonal => string.IsNullOrEmpty(Name) && string.Equals(Type, "User", StringComparison.OrdinalIgnoreCase);

    public bool HasDedicatedCapacity =>
        string.Equals(CapacitySku, "Premium", StringComparison.OrdinalIgnoreCase) && IsSharedOnPremium != true;
}
