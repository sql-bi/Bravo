using System;
using System.Collections.Generic;
using Bravo.Core.PowerBI.Service;
using Bravo.Platform.Windows.PowerBI.Service.Contracts;

namespace Bravo.Platform.Windows.PowerBI.Service;

// The rules below are those of 1.0.x, so the list contains the same models. An unknown kind of workspace or
// capacity doesn't remove a model from the list: the model is listed without an XMLA endpoint.
/// <summary>
/// Builds the semantic model list from two Power BI service responses: the account's workspaces, and the models
/// that the account can access with the workspace of each.
/// </summary>
internal static class SemanticModelMapper
{
    // The key that joins the personal workspace across the two responses, which identify it differently: the
    // workspace list by an ID, the model list by the user's ID.
    private const string PersonalWorkspaceKey = "personal";

    private const int PromotedStage = 1;
    private const int CertifiedStage = 2;

    /// <summary>
    /// Returns the models in <paramref name="sharedModels"/> whose workspace is in <paramref name="workspaces"/>,
    /// and the number of models skipped because their workspace isn't listed or they have no ID or name.
    /// </summary>
    public static (List<SemanticModel> Models, int SkippedCount) Map(
        IReadOnlyList<Workspace> workspaces,
        IReadOnlyList<SharedModel> sharedModels)
    {
        var workspacesByKey = IndexWorkspaces(workspaces);
        var models = new List<SemanticModel>();
        var skippedCount = 0;

        foreach (var shared in sharedModels)
        {
            var key = shared.IsInPersonalWorkspace ? PersonalWorkspaceKey : shared.WorkspaceObjectId;
            if (key is not null && workspacesByKey.TryGetValue(key, out var workspace) && TryCreateModel(shared, workspace) is { } model)
            {
                models.Add(model);
            }
            else
            {
                skippedCount++;
            }
        }

        return (models, skippedCount);
    }

    private static Dictionary<string, Workspace> IndexWorkspaces(IReadOnlyList<Workspace> workspaces)
    {
        var workspacesByKey = new Dictionary<string, Workspace>(StringComparer.OrdinalIgnoreCase);
        foreach (var workspace in workspaces)
        {
            var key = workspace.IsPersonal ? PersonalWorkspaceKey : workspace.Id;
            if (!string.IsNullOrEmpty(key))
            {
                workspacesByKey.TryAdd(key, workspace);
            }
        }

        return workspacesByKey;
    }

    private static SemanticModel? TryCreateModel(SharedModel shared, Workspace workspace)
    {
        if (shared.Model is not { DbName: { Length: > 0 } id, DisplayName: { Length: > 0 } name } model)
        {
            return null;
        }

        var onPremises = model.OnPremModelConnectionString is { Length: > 0 } connectionString
            ? OnPremisesConnectionString.Parse(connectionString)
            : (OnPremisesConnectionString?)null;
        var access = GetAccess(shared, model, workspace, onPremises);

        return new SemanticModel
        {
            Id = id,
            Name = name,
            WorkspaceName = NullIfEmpty(workspace.Name) ?? NullIfEmpty(shared.WorkspaceName),
            Owner = model.CreatorUser?.FullName,
            Endorsement = GetEndorsement(shared.GalleryItem),
            Access = access,
            OnPremisesServerName = access == SemanticModelAccess.OnPremisesAnalysisServices ? onPremises?.ServerName : null,
            OnPremisesDatabaseName = access == SemanticModelAccess.OnPremisesAnalysisServices ? onPremises?.DatabaseName : null,
        };
    }

    private static SemanticModelAccess GetAccess(
        SharedModel shared,
        ModelInfo model,
        Workspace workspace,
        OnPremisesConnectionString? onPremises)
    {
        // A model with a live connection keeps its server's connection string. That server, not the service,
        // runs the model's engine.
        if (onPremises is { } server)
        {
            return server.IsAzureAnalysisServices
                ? SemanticModelAccess.AzureAnalysisServices
                : SemanticModelAccess.OnPremisesAnalysisServices;
        }

        // The XMLA endpoint serves the models of a workspace on a dedicated capacity, except for the personal
        // workspace, push models, and Excel workbook models.
        var hasXmlaEndpoint = workspace.HasDedicatedCapacity
            && !shared.IsInPersonalWorkspace
            && !model.IsPushModel
            && !model.IsExcelWorkbook;

        return hasXmlaEndpoint ? SemanticModelAccess.XmlaEndpoint : SemanticModelAccess.ServiceOnly;
    }

    private static SemanticModelEndorsement GetEndorsement(GalleryItem? item)
    {
        // The service's other stages, such as a recommended model, aren't endorsements that the list shows.
        return item?.Stage switch
        {
            PromotedStage => SemanticModelEndorsement.Promoted,
            CertifiedStage => SemanticModelEndorsement.Certified,
            _ => SemanticModelEndorsement.None,
        };
    }

    private static string? NullIfEmpty(string? text)
    {
        return string.IsNullOrEmpty(text) ? null : text;
    }
}
