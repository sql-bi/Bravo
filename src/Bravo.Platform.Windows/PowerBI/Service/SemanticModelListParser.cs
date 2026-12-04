using System;
using System.Collections.Generic;
using System.Text.Json;
using Bravo.Core.PowerBI.Service;

namespace Bravo.Platform.Windows.PowerBI.Service;

// The Power BI service doesn't document these two responses. The rules below are those of 1.0.x, so the list
// contains the same models. Nothing here throws on an unknown value: a new kind of workspace or capacity must not
// empty every user's list.
/// <summary>
/// Parses the semantic models from two Power BI service responses: the account's workspaces, and the models that
/// the account can access with the workspace of each.
/// </summary>
internal static class SemanticModelListParser
{
    // The key that joins the personal workspace across the two responses, which identify it differently: the
    // workspace list by an ID, the model list by the user's ID.
    private const string PersonalWorkspaceKey = "personal";

    /// <summary>
    /// Returns the models in <paramref name="sharedModels"/> whose workspace is in <paramref name="workspaces"/>,
    /// and the number of models skipped because their workspace isn't listed or they have no ID or name.
    /// </summary>
    public static (List<SemanticModel> Models, int SkippedCount) Parse(JsonElement workspaces, JsonElement sharedModels)
    {
        var workspacesByKey = ParseWorkspaces(workspaces);
        var models = new List<SemanticModel>();
        var skippedCount = 0;
        if (sharedModels.ValueKind != JsonValueKind.Array)
        {
            return (models, skippedCount);
        }

        foreach (var shared in sharedModels.EnumerateArray())
        {
            var isPersonal = HasEnumValue(shared, "workspaceType", number: 3, name: "PersonalGroup");
            var key = isPersonal ? PersonalWorkspaceKey : ServiceRequest.GetString(shared, "workspaceObjectId");
            if (key is not null && workspacesByKey.TryGetValue(key, out var workspace) && TryParseModel(shared, workspace, isPersonal) is { } model)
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

    private static Dictionary<string, JsonElement> ParseWorkspaces(JsonElement workspaces)
    {
        var workspacesByKey = new Dictionary<string, JsonElement>(StringComparer.OrdinalIgnoreCase);
        if (workspaces.ValueKind != JsonValueKind.Array)
        {
            return workspacesByKey;
        }

        foreach (var workspace in workspaces.EnumerateArray())
        {
            // The personal workspace is the one of type User that has no name.
            var isPersonal = string.IsNullOrEmpty(ServiceRequest.GetString(workspace, "name"))
                && string.Equals(ServiceRequest.GetString(workspace, "type"), "User", StringComparison.OrdinalIgnoreCase);
            var key = isPersonal ? PersonalWorkspaceKey : ServiceRequest.GetString(workspace, "id");
            if (!string.IsNullOrEmpty(key))
            {
                workspacesByKey.TryAdd(key, workspace);
            }
        }

        return workspacesByKey;
    }

    private static SemanticModel? TryParseModel(JsonElement shared, JsonElement workspace, bool isPersonalWorkspace)
    {
        if (!shared.TryGetProperty("model", out var model) || model.ValueKind != JsonValueKind.Object)
        {
            return null;
        }

        var id = ServiceRequest.GetString(model, "dbName");
        var name = ServiceRequest.GetString(model, "displayName");
        if (string.IsNullOrEmpty(id) || string.IsNullOrEmpty(name))
        {
            return null;
        }

        var onPremises = ServiceRequest.GetString(model, "onPremModelConnectionString") is { Length: > 0 } connectionString
            ? OnPremisesConnectionString.Parse(connectionString)
            : (OnPremisesConnectionString?)null;
        var access = GetAccess(model, workspace, isPersonalWorkspace, onPremises);

        return new SemanticModel
        {
            Id = id,
            Name = name,
            WorkspaceName = NullIfEmpty(ServiceRequest.GetString(workspace, "name")) ?? NullIfEmpty(ServiceRequest.GetString(shared, "workspaceName")),
            Owner = GetOwner(model),
            Endorsement = GetEndorsement(shared),
            Access = access,
            OnPremisesServerName = access == SemanticModelAccess.OnPremisesAnalysisServices ? onPremises?.ServerName : null,
            OnPremisesDatabaseName = access == SemanticModelAccess.OnPremisesAnalysisServices ? onPremises?.DatabaseName : null,
        };
    }

    private static SemanticModelAccess GetAccess(
        JsonElement model,
        JsonElement workspace,
        bool isPersonalWorkspace,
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
        // workspace, push models (which receive their data through the REST API), and Excel workbook models.
        var isOnDedicatedCapacity = string.Equals(ServiceRequest.GetString(workspace, "capacitySku"), "Premium", StringComparison.OrdinalIgnoreCase)
            && !IsTrue(workspace, "isSharedOnPremium");
        var isPushModel = model.TryGetProperty("pushDataVersion", out var version)
            && version.ValueKind == JsonValueKind.Number
            && version.TryGetInt64(out var number)
            && number != 0;
        var isExcelWorkbook = string.Equals(ServiceRequest.GetString(model, "resourceName"), "ExcelModelResource", StringComparison.OrdinalIgnoreCase);

        return isOnDedicatedCapacity && !isPersonalWorkspace && !isPushModel && !isExcelWorkbook
            ? SemanticModelAccess.XmlaEndpoint
            : SemanticModelAccess.ServiceOnly;
    }

    private static string? GetOwner(JsonElement model)
    {
        if (!model.TryGetProperty("creatorUser", out var user) || user.ValueKind != JsonValueKind.Object)
        {
            return null;
        }

        var name = $"{ServiceRequest.GetString(user, "givenName")} {ServiceRequest.GetString(user, "familyName")}";

        return NullIfEmpty(name.Trim());
    }

    private static SemanticModelEndorsement GetEndorsement(JsonElement shared)
    {
        if (!shared.TryGetProperty("galleryItem", out var item) || item.ValueKind != JsonValueKind.Object)
        {
            return SemanticModelEndorsement.None;
        }

        if (HasEnumValue(item, "stage", number: 1, name: "Promoted"))
        {
            return SemanticModelEndorsement.Promoted;
        }

        // The service's other stages, such as a recommended model, aren't endorsements that the list shows.
        return HasEnumValue(item, "stage", number: 2, name: "Certified")
            ? SemanticModelEndorsement.Certified
            : SemanticModelEndorsement.None;
    }

    /// <summary>
    /// Returns whether the <paramref name="propertyName"/> property of <paramref name="item"/> has the given
    /// value of a service enumeration. The service writes the number; the name is accepted too.
    /// </summary>
    private static bool HasEnumValue(JsonElement item, string propertyName, long number, string name)
    {
        if (item.ValueKind != JsonValueKind.Object || !item.TryGetProperty(propertyName, out var value))
        {
            return false;
        }

        return value.ValueKind switch
        {
            JsonValueKind.Number => value.TryGetInt64(out var actual) && actual == number,
            JsonValueKind.String => string.Equals(value.GetString(), name, StringComparison.OrdinalIgnoreCase),
            _ => false,
        };
    }

    private static bool IsTrue(JsonElement item, string propertyName)
    {
        return item.TryGetProperty(propertyName, out var value) && value.ValueKind == JsonValueKind.True;
    }

    private static string? NullIfEmpty(string? text)
    {
        return string.IsNullOrEmpty(text) ? null : text;
    }
}
