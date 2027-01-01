using Bravo.Core.PowerBI.Service;

namespace Bravo.Host.PowerBI.Service;

internal sealed record ServiceSemanticModelInfo(
    string Id,
    string Name,
    string? WorkspaceName,
    string? Owner,
    ServiceEndorsement Endorsement,
    bool IsExternallyHosted)
{
    public ServiceSemanticModelInfo(ServiceSemanticModel model)
        : this(model.Id, model.Name, model.WorkspaceName, model.Owner, model.Endorsement, model.IsExternallyHosted)
    {
    }
}
