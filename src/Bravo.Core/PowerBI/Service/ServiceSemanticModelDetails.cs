using System;
using Bravo.Core.AnalysisServices;

namespace Bravo.Core.PowerBI.Service;

/// <summary>
/// Represents a semantic model with the information that Bravo needs to connect to it.
/// </summary>
/// <param name="Id">The identifier of the semantic model, which is also the ID of its database.</param>
/// <param name="Name">The current name of the semantic model.</param>
/// <param name="WorkspaceName">The current name of the workspace.</param>
/// <param name="MetadataAccess">Whether the user can read the definition of the model.</param>
/// <param name="IsReadOnly">Whether the XMLA endpoint refuses every change, which is its default setting.</param>
/// <param name="BackendAddress">The address of the service in the cloud of the account.</param>
internal sealed record ServiceSemanticModelDetails(
    string Id,
    string Name,
    string WorkspaceName,
    ServiceMetadataAccess MetadataAccess,
    bool IsReadOnly,
    Uri BackendAddress)
{
    /// <summary>
    /// Gets a name that no other semantic model in the workspace has. A connection to the workspace accepts it in place
    /// of <see cref="Name"/>.
    /// </summary>
    public string UniqueName => ServiceSemanticModelName.CreateUniqueName(Name, Id);

    /// <summary>
    /// Creates the connection string for a live connection, which can only query the semantic model. Excel uses the
    /// same type of connection, and it works even without an XMLA endpoint. The connection string contains the token,
    /// so never show it.
    /// </summary>
    public string CreateLiveConnectionString(string applicationName, ServiceToken token)
    {
        var builder = new AnalysisServicesConnectionStringBuilder
        {
            DataSource = $"pbiazure://{BackendAddress.Host}/",
            InitialCatalog = $"sobe_wowvirtualserver-{Id}",
            // For this type of address, the library needs the token before it reads the connection's own AccessToken
            // property.
            AccessToken = token.Value,
            ApplicationName = applicationName,
        };

        return builder.ConnectionString;
    }

    /// <summary>
    /// Creates a connection string with the address of the workspace's XMLA endpoint. With a database name, the
    /// connection works even if the workspace doesn't have the endpoint.
    /// </summary>
    public string CreateWorkspaceConnectionString(string applicationName, string? databaseName = null)
    {
        var builder = new AnalysisServicesConnectionStringBuilder
        {
            DataSource = $"powerbi://{BackendAddress.Host}/v1.0/myorg/{Uri.EscapeDataString(WorkspaceName)}",
            InitialCatalog = databaseName,
            ApplicationName = applicationName,
        };

        return builder.ConnectionString;
    }
}
