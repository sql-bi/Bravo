using System.Collections.Generic;
using System.Linq;
using Bravo.Core.PowerBI.Service;
using Bravo.Host.Diagnostics;
using Microsoft.AspNetCore.Mvc;

namespace Bravo.Host.DataModel;

/// <summary>
/// Represents what the user can read of a semantic model: <paramref name="Model"/>, or only <paramref name="Tables"/>.
/// <paramref name="Problem"/> is the error from the XMLA endpoint, if there was one.
/// </summary>
internal sealed record ServiceSemanticModelContentInfo(
    string Name,
    ServiceMetadataAccess MetadataAccess,
    ModelInfo? Model,
    IReadOnlyList<ServiceTableInfo> Tables,
    ProblemDetails? Problem)
{
    public ServiceSemanticModelContentInfo(ServiceSemanticModelContent content)
        : this(
            content.Name,
            content.MetadataAccess,
            content.Model is null ? null : new ModelInfo(content.Model),
            [.. content.Tables.Select(table => new ServiceTableInfo(table))],
            content.XmlaError?.ToProblemDetails())
    {
    }
}
