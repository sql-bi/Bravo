using Bravo.Core.PowerBI.Service;

namespace Bravo.Api.PowerBI.Service;

/// <summary>
/// A Power BI semantic model that the signed-in account can access.
/// </summary>
public sealed record SemanticModelDetails
{
    /// <summary>
    /// The model ID assigned by the Power BI service. It doesn't change when the model is renamed. Requests
    /// identify a model by this ID.
    /// </summary>
    public required string Id { get; init; }

    /// <summary>
    /// The model name.
    /// </summary>
    public required string Name { get; init; }

    /// <summary>
    /// The workspace name. Omitted for a personal workspace that the service doesn't name.
    /// </summary>
    public string? WorkspaceName { get; init; }

    /// <summary>
    /// The name of the user who created the model. Omitted if the service returns none.
    /// </summary>
    public string? Owner { get; init; }

    /// <summary>
    /// The model's endorsement in the Power BI service.
    /// </summary>
    public required SemanticModelEndorsement Endorsement { get; init; }

    /// <summary>
    /// Whether the application can open the model and, if not, why.
    /// </summary>
    public required SemanticModelConnectionMode ConnectionMode { get; init; }

    internal static SemanticModelDetails FromModel(SemanticModel model)
    {
        // The model's server, such as the target of a live connection, stays in the host. Requests identify a
        // model by ID, and the host looks the server up in its own list.
        return new SemanticModelDetails
        {
            Id = model.Id,
            Name = model.Name,
            WorkspaceName = model.WorkspaceName,
            Owner = model.Owner,
            Endorsement = model.Endorsement,
            ConnectionMode = model.ConnectionMode,
        };
    }
}
