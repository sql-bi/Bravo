using System;
using System.Collections.Generic;
using System.Data.Common;
using System.Net.Http;
using System.Threading;
using System.Threading.Tasks;
using Bravo.Core.PowerBIService;
using Microsoft.Extensions.Logging;

namespace Bravo.Platform.Windows.PowerBIService;

/// <summary>
/// Provides the semantic models that a signed-in account can access, from two requests to the Power BI cluster that
/// serves its tenant: the account's workspaces, and the models that the account can access with the workspace of
/// each.
/// </summary>
/// <remarks>
/// Neither request is part of the documented Power BI REST API, which needs an application registration of its own
/// and lists other models. The host creates the <see cref="HttpClient"/> with <c>IHttpClientFactory</c>, so the
/// requests go through the proxy that the user settings specify, and a request that doesn't reach the service fails
/// with a network error code.
/// </remarks>
public sealed partial class SemanticModelSource(HttpClient httpClient, ILogger<SemanticModelSource> logger) : ISemanticModelSource
{
    // The key that joins the personal workspace across the two responses, which identify it differently: the
    // workspace list with an ID, and the model list with the ID of the user.
    private const string PersonalWorkspaceKey = "personal";

    // The service's number for the personal workspace in the model list.
    private const int PersonalWorkspaceType = 3;

    private const int PromotedStage = 1;
    private const int CertifiedStage = 2;

    private readonly HttpClient _httpClient = httpClient;
    private readonly ILogger<SemanticModelSource> _logger = logger;

    public async Task<IReadOnlyList<SemanticModel>> GetSemanticModelsAsync(PowerBIProfile profile, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(profile);

        var accessToken = await profile.Credential.GetAccessTokenAsync(cancellationToken).ConfigureAwait(false);

        // Neither request needs the result of the other, so they run at the same time.
        var workspaces = GetAsync<Workspace?[]>(profile, "powerbi/databases/v201606/workspaces", accessToken, cancellationToken);
        var sharedModels = GetAsync<SharedModel?[]>(profile, "metadata/v201901/gallery/sharedDatasets", accessToken, cancellationToken);
        await Task.WhenAll(workspaces, sharedModels).ConfigureAwait(false);

        var workspacesByKey = IndexWorkspaces(await workspaces.ConfigureAwait(false) ?? []);
        var sharedModelList = await sharedModels.ConfigureAwait(false) ?? [];
        var models = new List<SemanticModel>();
        foreach (var sharedModel in sharedModelList)
        {
            if (sharedModel is not null && CreateModel(sharedModel, workspacesByKey) is { } model)
            {
                models.Add(model);
            }
        }

        Log.SemanticModelsListed(_logger, models.Count, sharedModelList.Length - models.Count);

        return models;
    }

    private async Task<T?> GetAsync<T>(
        PowerBIProfile profile,
        string path,
        PowerBIAccessToken accessToken,
        CancellationToken cancellationToken)
        where T : class
    {
        var uri = new Uri(profile.ClusterAddress, path);
        using var response = await _httpClient
            .SendToPowerBIAsync(HttpMethod.Get, uri, accessToken, content: null, cancellationToken)
            .ConfigureAwait(false);

        return await response.ReadPowerBIJsonAsync<T>(cancellationToken).ConfigureAwait(false);
    }

    private static Dictionary<string, Workspace> IndexWorkspaces(Workspace?[] workspaces)
    {
        var workspacesByKey = new Dictionary<string, Workspace>(StringComparer.OrdinalIgnoreCase);
        foreach (var workspace in workspaces)
        {
            if (workspace is null)
            {
                continue;
            }

            // The service lists the personal workspace ("My workspace") as a workspace of type User without a name.
            var isPersonal = string.IsNullOrEmpty(workspace.Name)
                && string.Equals(workspace.Type, "User", StringComparison.OrdinalIgnoreCase);
            var key = isPersonal ? PersonalWorkspaceKey : workspace.Id;
            if (!string.IsNullOrEmpty(key))
            {
                workspacesByKey.TryAdd(key, workspace);
            }
        }

        return workspacesByKey;
    }

    // Returns null for a model that has no ID or name, or whose workspace isn't listed. An unknown kind of workspace
    // or capacity doesn't skip a model: the model is listed without an XMLA endpoint.
    private static SemanticModel? CreateModel(SharedModel sharedModel, Dictionary<string, Workspace> workspacesByKey)
    {
        var isPersonal = sharedModel.WorkspaceType == PersonalWorkspaceType;
        var key = isPersonal ? PersonalWorkspaceKey : sharedModel.WorkspaceObjectId;
        if (key is null
            || !workspacesByKey.TryGetValue(key, out var workspace)
            || sharedModel.Model is not { DbName: { Length: > 0 } id, DisplayName: { Length: > 0 } name } model)
        {
            return null;
        }

        var (access, onPremisesServerName, onPremisesDatabaseName) = GetAccess(model, workspace, isPersonal);
        var owner = $"{model.CreatorUser?.GivenName} {model.CreatorUser?.FamilyName}".Trim();

        return new SemanticModel
        {
            Id = id,
            Name = name,
            WorkspaceName = NullIfEmpty(workspace.Name) ?? NullIfEmpty(sharedModel.WorkspaceName),
            Owner = NullIfEmpty(owner),
            Endorsement = sharedModel.GalleryItem?.Stage switch
            {
                PromotedStage => SemanticModelEndorsement.Promoted,
                CertifiedStage => SemanticModelEndorsement.Certified,

                // The other stages of the service, such as a recommended model, aren't endorsements.
                _ => SemanticModelEndorsement.None,
            },
            Access = access,
            OnPremisesServerName = onPremisesServerName,
            OnPremisesDatabaseName = onPremisesDatabaseName,
        };
    }

    private static (SemanticModelAccess Access, string? ServerName, string? DatabaseName) GetAccess(
        ModelInfo model,
        Workspace workspace,
        bool isPersonal)
    {
        // A model with a live connection has the connection string of its server, and that server runs the model.
        // Only the server and the database are read from the connection string. Anything else, such as credentials,
        // never reaches a connection that the application makes.
        if (model.OnPremModelConnectionString is { Length: > 0 } connectionString
            && ParseConnectionString(connectionString) is { ServerName: { } serverName } server)
        {
            // An Azure Analysis Services server has the asazure scheme, or the link scheme for a server alias:
            // https://learn.microsoft.com/analysis-services/azure-analysis-services/analysis-services-server-alias
            var isAzureAnalysisServices = serverName.StartsWith("asazure://", StringComparison.OrdinalIgnoreCase)
                || serverName.StartsWith("link://", StringComparison.OrdinalIgnoreCase);

            return isAzureAnalysisServices
                ? (SemanticModelAccess.AzureAnalysisServices, null, null)
                : (SemanticModelAccess.OnPremisesAnalysisServices, serverName, server.DatabaseName);
        }

        // The XMLA endpoint serves the models of a workspace on a dedicated capacity, except for the personal
        // workspace, push models, and Excel workbooks.
        var hasDedicatedCapacity = string.Equals(workspace.CapacitySku, "Premium", StringComparison.OrdinalIgnoreCase)
            && workspace.IsSharedOnPremium != true;
        var isPushModel = model.PushDataVersion is not (null or 0);
        var isExcelWorkbook = string.Equals(model.ResourceName, "ExcelModelResource", StringComparison.OrdinalIgnoreCase);
        var hasXmlaEndpoint = hasDedicatedCapacity && !isPersonal && !isPushModel && !isExcelWorkbook;

        return (hasXmlaEndpoint ? SemanticModelAccess.XmlaEndpoint : SemanticModelAccess.ServiceOnly, null, null);
    }

    // Returns no server for text that isn't a connection string.
    private static (string? ServerName, string? DatabaseName) ParseConnectionString(string connectionString)
    {
        var builder = new DbConnectionStringBuilder();
        try
        {
            builder.ConnectionString = connectionString;
        }
        catch (ArgumentException)
        {
            return default;
        }

        return (GetValue(builder, "Data Source"), GetValue(builder, "Initial Catalog"));

        static string? GetValue(DbConnectionStringBuilder builder, string keyword)
        {
            return builder.TryGetValue(keyword, out var value) && value is string text ? NullIfEmpty(text.Trim()) : null;
        }
    }

    private static string? NullIfEmpty(string? text)
    {
        return string.IsNullOrEmpty(text) ? null : text;
    }

    private sealed record Workspace(string? Id, string? Name, string? Type, string? CapacitySku, bool? IsSharedOnPremium);

    private sealed record SharedModel(
        string? WorkspaceObjectId,
        string? WorkspaceName,
        int? WorkspaceType,
        ModelInfo? Model,
        GalleryItem? GalleryItem);

    private sealed record ModelInfo(
        string? DisplayName,
        string? DbName,
        string? ResourceName,
        string? OnPremModelConnectionString,
        long? PushDataVersion,
        UserInfo? CreatorUser);

    private sealed record UserInfo(string? GivenName, string? FamilyName);

    private sealed record GalleryItem(int? Stage);

    private static partial class Log
    {
        [LoggerMessage(
            EventId = 1,
            Level = LogLevel.Information,
            Message = "Listed {Count} semantic models of the Power BI service and skipped {SkippedCount} without an ID, a name, or a listed workspace.")]
        public static partial void SemanticModelsListed(ILogger logger, int count, int skippedCount);
    }
}
