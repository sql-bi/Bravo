namespace Bravo.Core.PowerBI.Service;

/// <summary>
/// Represents a semantic model that the user can see in the Power BI service. Bravo's page calls it a dataset.
/// </summary>
/// <param name="Id">The identifier of the semantic model, which is also the ID of its database.</param>
/// <param name="Name">The name of the semantic model, which may not be unique in its workspace.</param>
/// <param name="WorkspaceName">The name of the workspace, if the service returns it.</param>
/// <param name="Owner">The name of the person who created the semantic model, if the service returns it.</param>
/// <param name="Endorsement">The endorsement by the organization.</param>
/// <param name="IsOnPremises">Whether an Analysis Services server hosts the model instead of the service.</param>
internal sealed record ServiceSemanticModel(
    string Id,
    string Name,
    string? WorkspaceName,
    string? Owner,
    ServiceEndorsement Endorsement,
    bool IsOnPremises);
