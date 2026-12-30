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
    string WorkspaceName,
    ServiceMetadataAccess MetadataAccess,
    ModelInfo? Model,
    IReadOnlyList<ServiceTableInfo> Tables,
    ProblemDetails? Problem)
{
    public ServiceSemanticModelContentInfo(ServiceSemanticModelContent content)
        : this(
            content.Name,
            content.WorkspaceName,
            content.MetadataAccess,
            CreateModelInfo(content),
            [.. content.Tables.Select(table => new ServiceTableInfo(table))],
            content.XmlaError?.ToProblemDetails())
    {
    }

    private static ModelInfo? CreateModelInfo(ServiceSemanticModelContent content)
    {
        if (content.Model is null)
        {
            return null;
        }

        var model = new ModelInfo(content.Model);

        return model with
        {
            IsReadOnly = model.IsReadOnly || content.IsReadOnly,
        };
    }
}
