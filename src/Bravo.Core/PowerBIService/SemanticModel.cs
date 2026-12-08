namespace Bravo.Core.PowerBIService;

/// <summary>
/// Represents a Power BI semantic model that the signed-in account can access.
/// </summary>
public sealed record SemanticModel
{
    /// <summary>
    /// Gets the ID that the Power BI service assigned to the model, which is also the name of its database in the
    /// service. It doesn't change when the model is renamed.
    /// </summary>
    public required string Id { get; init; }

    /// <summary>
    /// Gets the name of the model.
    /// </summary>
    public required string Name { get; init; }

    /// <summary>
    /// Gets the name of the model's workspace, or <see langword="null"/> for a personal workspace that the service
    /// doesn't name.
    /// </summary>
    public string? WorkspaceName { get; init; }

    /// <summary>
    /// Gets the name of the user who created the model, or <see langword="null"/> if the service returns none.
    /// </summary>
    public string? Owner { get; init; }

    /// <summary>
    /// Gets the endorsement of the model.
    /// </summary>
    public required SemanticModelEndorsement Endorsement { get; init; }

    /// <summary>
    /// Gets a value that specifies where the model's Analysis Services instance runs.
    /// </summary>
    public required SemanticModelAccess Access { get; init; }

    /// <summary>
    /// Gets the name of the server that the model has a live connection to, when <see cref="Access"/> is
    /// <see cref="SemanticModelAccess.OnPremisesAnalysisServices"/>.
    /// </summary>
    public string? OnPremisesServerName { get; init; }

    /// <summary>
    /// Gets the name of the database on <see cref="OnPremisesServerName"/> that holds the model, if the service
    /// returns one.
    /// </summary>
    public string? OnPremisesDatabaseName { get; init; }

    /// <summary>
    /// Gets a value that specifies whether the application can open the model.
    /// </summary>
    public SemanticModelConnectionMode ConnectionMode => Access == SemanticModelAccess.AzureAnalysisServices
        ? SemanticModelConnectionMode.UnsupportedAzureAnalysisServices
        : SemanticModelConnectionMode.Supported;
}
