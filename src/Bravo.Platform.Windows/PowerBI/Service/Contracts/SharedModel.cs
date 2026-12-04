using System.Text.Json.Serialization;

namespace Bravo.Platform.Windows.PowerBI.Service.Contracts;

/// <summary>
/// An item in the list of the semantic models that the signed-in account can access: a model with its workspace
/// and its endorsement.
/// </summary>
internal sealed record SharedModel
{
    // The service's number for the personal workspace ("PersonalGroup").
    private const int PersonalWorkspaceType = 3;

    [JsonPropertyName("workspaceObjectId")]
    public string? WorkspaceObjectId { get; init; }

    [JsonPropertyName("workspaceName")]
    public string? WorkspaceName { get; init; }

    [JsonPropertyName("workspaceType")]
    public int? WorkspaceType { get; init; }

    [JsonPropertyName("model")]
    public ModelInfo? Model { get; init; }

    [JsonPropertyName("galleryItem")]
    public GalleryItem? GalleryItem { get; init; }

    public bool IsInPersonalWorkspace => WorkspaceType == PersonalWorkspaceType;
}
