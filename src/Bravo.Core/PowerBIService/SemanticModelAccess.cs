namespace Bravo.Core.PowerBIService;

/// <summary>
/// Specifies where the Analysis Services instance of a semantic model runs, which determines how the application
/// connects to it.
/// </summary>
public enum SemanticModelAccess
{
    // The members start at 1 so that the default value of the enum isn't a valid value.

    /// <summary>
    /// The workspace is on a capacity with an XMLA endpoint, through which the Tabular Object Model can read and
    /// change the model.
    /// </summary>
    XmlaEndpoint = 1,

    /// <summary>
    /// The model is a live connection to an Analysis Services server in the organization, which the application
    /// connects to with the user's Windows identity.
    /// </summary>
    OnPremisesAnalysisServices = 2,

    /// <summary>
    /// The model is a live connection to Azure Analysis Services, which needs an access token of its own.
    /// </summary>
    AzureAnalysisServices = 3,

    /// <summary>
    /// The workspace has no XMLA endpoint. The service runs queries on the model, but the Tabular Object Model
    /// can't read it.
    /// </summary>
    ServiceOnly = 4,
}
