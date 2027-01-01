namespace Bravo.Core.PowerBI.Service;

/// <summary>
/// Represents a semantic model that the user can see in the Power BI service. Bravo's page calls it a dataset.
/// </summary>
/// <param name="Id">The identifier of the semantic model, which is also the ID of its database.</param>
/// <param name="Name">The name of the semantic model, which may not be unique in its workspace.</param>
/// <param name="WorkspaceName">The name of the workspace, if the service returns it.</param>
/// <param name="Owner">The name of the person who created the semantic model, if the service returns it.</param>
/// <param name="Endorsement">The endorsement by the organization.</param>
/// <param name="ServerConnectionString">
/// The connection string of the Analysis Services server that hosts the model, or <see langword="null"/> if the service
/// itself does. Never show it, because it may contain a password.
/// </param>
internal sealed record ServiceSemanticModel(
    string Id,
    string Name,
    string? WorkspaceName,
    string? Owner,
    ServiceEndorsement Endorsement,
    string? ServerConnectionString)
{
    /// <summary>
    /// Gets a value indicating whether an Analysis Services server, on premises or in Azure, hosts the model.
    /// </summary>
    public bool IsExternallyHosted => ServerConnectionString is not null;

    // By default, a record prints all its properties.
    public override string ToString()
    {
        return Name;
    }
}
