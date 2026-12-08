namespace Bravo.Core.PowerBIService;

// The OpenAPI document doesn't include enum member summaries, so the summary below describes each value. The web UI
// shows its own message for each member name.
/// <summary>
/// Specifies whether the application can open a semantic model, and if not, why. <c>Supported</c>: it can.
/// <c>UnsupportedAzureAnalysisServices</c>: the model is a live connection to Azure Analysis Services, which the
/// application doesn't support.
/// </summary>
public enum SemanticModelConnectionMode
{
    // The members start at 1 so that the default value of the enum isn't a valid mode.
    Supported = 1,
    UnsupportedAzureAnalysisServices = 2,
}
