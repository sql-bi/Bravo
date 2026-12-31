using System.Text.Json.Serialization;
using Bravo.Core.PowerBI.Service;

namespace Bravo.Host.PowerBI.Service;

/// <summary>
/// Represents the name of the semantic model to open when Bravo starts. The page sends it back to find the semantic
/// model.
/// </summary>
[method: JsonConstructor]
internal sealed record ServiceSemanticModelNameInfo(string Organization, string WorkspaceName, string Name)
{
    public ServiceSemanticModelNameInfo(ServiceSemanticModelName name)
        : this(name.Organization, name.WorkspaceName, name.Name)
    {
    }

    public ServiceSemanticModelName ToServiceSemanticModelName()
    {
        return new ServiceSemanticModelName(Organization, WorkspaceName, Name);
    }
}
