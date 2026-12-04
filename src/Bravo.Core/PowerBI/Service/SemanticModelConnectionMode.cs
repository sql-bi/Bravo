namespace Bravo.Core.PowerBI.Service;

// The type summary describes each value because the OpenAPI document includes an enum's summary but not the
// summaries of its members.
/// <summary>
/// Whether the application can open a semantic model. <c>Supported</c>: it can.
/// <c>UnsupportedAzureAnalysisServices</c>: the model is a live connection to Azure Analysis Services, which the
/// application doesn't support.
/// </summary>
public enum SemanticModelConnectionMode
{
    // Members start at 1 so that default(SemanticModelConnectionMode), the value of an unassigned field, isn't a
    // valid mode.
    Supported = 1,
    UnsupportedAzureAnalysisServices = 2,
}
