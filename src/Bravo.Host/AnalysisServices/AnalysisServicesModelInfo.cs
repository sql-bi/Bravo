using Bravo.Core.AnalysisServices.Servers;

namespace Bravo.Host.AnalysisServices;

/// <summary>
/// Represents a model on an Analysis Services server. The page never gets the connection string.
/// </summary>
internal sealed record AnalysisServicesModelInfo(string Id, string Name)
{
    public AnalysisServicesModelInfo(AnalysisServicesModel model)
        : this(model.Id, model.Name)
    {
    }
}
