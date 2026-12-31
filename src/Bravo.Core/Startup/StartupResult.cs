using Bravo.Core.AnalysisServices;
using Bravo.Core.PowerBI.Desktop;
using Bravo.Core.PowerBI.Service;

namespace Bravo.Core.Startup;

/// <summary>
/// Represents what the page shows for a start of Bravo: a model, an error, or both if the arguments identify a model
/// but also contain a mistake. It's empty if there are no arguments.
/// </summary>
internal sealed record StartupResult
{
    public DesktopReport? Report { get; init; }

    /// <summary>
    /// Gets the ID of a semantic model in the Power BI service. Power BI Desktop passes the ID for most reports.
    /// </summary>
    public string? SemanticModelId { get; init; }

    /// <summary>
    /// Gets the name of a semantic model in the Power BI service. Power BI Desktop passes the name instead of the ID for
    /// most projects (PBIP), and for a report that connects to the address of a workspace.
    /// </summary>
    public ServiceSemanticModelName? SemanticModelName { get; init; }

    /// <summary>
    /// Gets a model on an Analysis Services server.
    /// </summary>
    public AnalysisServicesModel? ServerModel { get; init; }

    public Error? Error { get; init; }
}
