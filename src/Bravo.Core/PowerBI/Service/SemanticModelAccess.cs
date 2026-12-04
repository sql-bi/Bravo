namespace Bravo.Core.PowerBI.Service;

/// <summary>
/// Where the Analysis Services engine of a semantic model runs, which determines how to connect to it.
/// </summary>
public enum SemanticModelAccess
{
    // Members start at 1 so that default(SemanticModelAccess), the value of an unassigned field, isn't a valid
    // value.

    /// <summary>
    /// The workspace's capacity has an XMLA endpoint. A connection reads and changes the model's metadata through
    /// the Tabular Object Model.
    /// </summary>
    XmlaEndpoint = 1,

    /// <summary>
    /// The model is a live connection to an Analysis Services server in the organization. A connection goes
    /// directly to that server with the user's Windows identity.
    /// </summary>
    OnPremisesAnalysisServices = 2,

    /// <summary>
    /// The model is a live connection to Azure Analysis Services, which requires its own access token.
    /// </summary>
    AzureAnalysisServices = 3,

    /// <summary>
    /// The workspace has no XMLA endpoint. The service runs queries on the model but doesn't expose its metadata
    /// through the Tabular Object Model.
    /// </summary>
    ServiceOnly = 4,
}
