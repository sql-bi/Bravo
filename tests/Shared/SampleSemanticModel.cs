using System.Collections.Generic;

namespace Bravo.Tests.Shared;

/// <summary>
/// A semantic model of <see cref="FakeServiceHandler"/>, with the values that the Power BI service returns for it. By
/// default, its workspace is on a capacity and the user has write permission.
/// </summary>
internal sealed record SampleSemanticModel(string Id, string Name)
{
    public string WorkspaceId { get; init; } = "aaaaaaaa-0000-0000-0000-000000000000";

    public string WorkspaceName { get; init; } = "Finance";

    public string WorkspaceType { get; init; } = "AppFolder";

    public string CapacitySkuTier { get; init; } = "DataCapacity";

    public int XmlaEndpointSettings { get; init; } = 2;

    public int Permissions { get; init; } = 15;

    public int Stage { get; init; }

    public string? OnPremConnectionString { get; init; }

    public object CreateListElement()
    {
        return new
        {
            workspaceObjectId = WorkspaceId,
            workspaceName = WorkspaceName,
            workspaceType = 1,
            permissions = Permissions,
            galleryItem = new { stage = Stage },
            // This is a dictionary because the service returns two fields whose names differ only in case.
            model = new Dictionary<string, object?>
            {
                ["id"] = 1,
                ["displayName"] = Name,
                ["dbName"] = Id,
                ["vsName"] = "sobe_wowvirtualserver",
                ["creatorUser"] = new { givenName = "Ada", familyName = "Rossi", emailAddress = "ada@contoso.com" },
                ["onPremModelConnectionString"] = OnPremConnectionString,
                ["LastRefreshTime"] = "2026-12-30T10:00:00Z",
                ["lastRefreshTime"] = "/Date(1798624800000)/",
            },
        };
    }

    public object CreateDetails()
    {
        return new
        {
            workspace = new
            {
                id = WorkspaceId,
                name = WorkspaceName,
                type = WorkspaceType,
                capacitySkuTier = CapacitySkuTier,
                capacityObjectId = "bbbbbbbb-0000-0000-0000-000000000000",
                xmlaEndpointSettings = XmlaEndpointSettings,
                isMyFolderOwner = false,
            },
            model = new
            {
                id = 1,
                databaseName = Id,
                displayName = Name,
                permissions = Permissions,
            },
        };
    }
}
