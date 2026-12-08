using Bravo.Core.PowerBIService;

namespace Bravo.Api.PowerBIService;

/// <summary>
/// A Power BI semantic model that the signed-in account can access.
/// </summary>
public sealed record SemanticModelDetails
{
    /// <summary>
    /// The ID that the Power BI service assigned to the model, which identifies the model in a request. It doesn't
    /// change when the model is renamed.
    /// </summary>
    public required string Id { get; init; }

    /// <summary>
    /// The name of the model.
    /// </summary>
    public required string Name { get; init; }

    /// <summary>
    /// The name of the model's workspace. It's omitted for a personal workspace that the service doesn't name.
    /// </summary>
    public string? WorkspaceName { get; init; }

    /// <summary>
    /// The name of the user who created the model. It's omitted if the service returns none.
    /// </summary>
    public string? Owner { get; init; }

    /// <summary>
    /// The endorsement of the model in the Power BI service.
    /// </summary>
    public required SemanticModelEndorsement Endorsement { get; init; }

    /// <summary>
    /// Whether the application can open the model, and if not, why.
    /// </summary>
    public required SemanticModelConnectionMode ConnectionMode { get; init; }

    internal static SemanticModelDetails FromModel(SemanticModel model)
    {
        // The server of a model, such as the server of a live connection, stays in the host. A request identifies a
        // model by its ID, and the host finds the server in the list of the service.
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
