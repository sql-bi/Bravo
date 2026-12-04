namespace Bravo.Core.PowerBI.Service;

/// <summary>
/// A Power BI semantic model that the signed-in account can access.
/// </summary>
public sealed record SemanticModel
{
    /// <summary>
    /// The model ID assigned by the Power BI service, which is also its database ID in the service's Analysis
    /// Services engine. It doesn't change when the model is renamed.
    /// </summary>
    public required string Id { get; init; }

    public required string Name { get; init; }

    /// <summary>
    /// The workspace name, or <see langword="null"/> for a personal workspace that the service doesn't name.
    /// </summary>
    public string? WorkspaceName { get; init; }

    /// <summary>
    /// The name of the user who created the model, or <see langword="null"/> if the service returns none.
    /// </summary>
    public string? Owner { get; init; }

    public required SemanticModelEndorsement Endorsement { get; init; }

    public required SemanticModelAccess Access { get; init; }

    /// <summary>
    /// The model's server, when <see cref="Access"/> is
    /// <see cref="SemanticModelAccess.OnPremisesAnalysisServices"/>.
    /// </summary>
    public string? OnPremisesServerName { get; init; }

    /// <summary>
    /// The model's database on <see cref="OnPremisesServerName"/>.
    /// </summary>
    public string? OnPremisesDatabaseName { get; init; }

    /// <summary>
    /// Whether the application can open the model and, if not, why.
    /// </summary>
    public SemanticModelConnectionMode ConnectionMode
    {
        get
        {
            // A model without an XMLA endpoint also counts as supported: 1.0.x opens it over a query connection.
            return Access == SemanticModelAccess.AzureAnalysisServices
                ? SemanticModelConnectionMode.UnsupportedAzureAnalysisServices
                : SemanticModelConnectionMode.Supported;
        }
    }
}
