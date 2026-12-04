using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.Json;
using Bravo.Core.PowerBI.Service;
using Bravo.Platform.Windows.PowerBI.Service;
using Xunit;

namespace Bravo.Platform.Windows.Tests.PowerBI.Service;

// The two responses are written the way 1.0.x reads them from the service: a workspace's type and capacity are
// names, and a model's workspace type and endorsement stage are numbers.
public sealed class SemanticModelListParserTests
{
    private const string FinanceId = "aaaaaaaa-0000-0000-0000-000000000001";
    private const string SalesId = "11111111-aaaa-bbbb-cccc-000000000001";

    private static readonly string s_financeJson = CreateWorkspaceJson(FinanceId, "Finance", "Folder", "Premium");

    [Fact]
    public void Parse_ModelInDedicatedCapacityWorkspace_ReturnsNamesOwnerAndXmlaEndpointAccess()
    {
        var sharedModel = CreateSharedModelJson(FinanceId.ToUpperInvariant(), CreateModelJson(SalesId, "Sales"), stage: 2);

        var (models, skippedCount) = Parse([s_financeJson], [sharedModel]);

        var model = Assert.Single(models);
        Assert.Equal(0, skippedCount);
        Assert.Equal(SalesId, model.Id);
        Assert.Equal("Sales", model.Name);
        Assert.Equal("Finance", model.WorkspaceName);
        Assert.Equal("Ada Lovelace", model.Owner);
        Assert.Equal(SemanticModelEndorsement.Certified, model.Endorsement);
        Assert.Equal(SemanticModelAccess.XmlaEndpoint, model.Access);
        Assert.Null(model.OnPremisesServerName);
    }

    [Theory]
    [InlineData("null", SemanticModelEndorsement.None)]
    [InlineData("0", SemanticModelEndorsement.None)]
    [InlineData("1", SemanticModelEndorsement.Promoted)]
    [InlineData("2", SemanticModelEndorsement.Certified)]
    [InlineData("3", SemanticModelEndorsement.None)]
    [InlineData("4", SemanticModelEndorsement.None)]
    [InlineData("\"Certified\"", SemanticModelEndorsement.Certified)]
    public void Parse_GalleryStage_MapsToEndorsement(string stage, SemanticModelEndorsement expected)
    {
        var sharedModel = CreateSharedModelJson(FinanceId, CreateModelJson(SalesId, "Sales"))
            .Replace("\"stage\": 0", $"\"stage\": {stage}", StringComparison.Ordinal);

        var (models, _) = Parse([s_financeJson], [sharedModel]);

        Assert.Equal(expected, Assert.Single(models).Endorsement);
    }

    [Theory]
    [InlineData("Shared", "false")]
    [InlineData("Premium", "true")]
    [InlineData("FutureSku", "false")]
    public void Parse_ModelInWorkspaceWithoutDedicatedCapacity_ReturnsServiceOnlyAccess(string capacitySku, string isSharedOnPremium)
    {
        var workspace = CreateWorkspaceJson(FinanceId, "Finance", "Folder", capacitySku, isSharedOnPremium);

        var (models, _) = Parse([workspace], [CreateSharedModelJson(FinanceId, CreateModelJson(SalesId, "Sales"))]);

        Assert.Equal(SemanticModelAccess.ServiceOnly, Assert.Single(models).Access);
    }

    // The two responses identify the personal workspace differently, so it is matched by workspace type, and
    // its name comes from the model.
    [Fact]
    public void Parse_ModelInPersonalWorkspace_MatchesByWorkspaceTypeAndReturnsServiceOnlyAccess()
    {
        var personalWorkspace = CreateWorkspaceJson("bbbbbbbb-0000-0000-0000-000000000002", string.Empty, "User", "Premium");
        var sharedModel = CreateSharedModelJson(
            "cccccccc-0000-0000-0000-000000000003",
            CreateModelJson(SalesId, "Sales"),
            workspaceType: 3,
            workspaceName: "My workspace");

        var (models, skippedCount) = Parse([s_financeJson, personalWorkspace], [sharedModel]);

        var model = Assert.Single(models);
        Assert.Equal(0, skippedCount);
        Assert.Equal("My workspace", model.WorkspaceName);
        Assert.Equal(SemanticModelAccess.ServiceOnly, model.Access);
    }

    [Theory]
    [InlineData("\"pushDataVersion\": 1")]
    [InlineData("\"resourceName\": \"ExcelModelResource\"")]
    public void Parse_PushModelOrExcelWorkbookModel_ReturnsServiceOnlyAccess(string member)
    {
        var (models, _) = Parse([s_financeJson], [CreateSharedModelJson(FinanceId, CreateModelJson(SalesId, "Sales", member))]);

        Assert.Equal(SemanticModelAccess.ServiceOnly, Assert.Single(models).Access);
    }

    [Fact]
    public void Parse_LiveConnectionToOnPremisesServer_KeepsOnlyServerAndDatabaseFromConnectionString()
    {
        var member = "\"onPremModelConnectionString\": \"Data Source=ssas.bravo.test;Initial Catalog=Sales DW;Password=secret\"";

        var (models, _) = Parse([s_financeJson], [CreateSharedModelJson(FinanceId, CreateModelJson(SalesId, "Sales", member))]);

        var model = Assert.Single(models);
        Assert.Equal(SemanticModelAccess.OnPremisesAnalysisServices, model.Access);
        Assert.Equal("ssas.bravo.test", model.OnPremisesServerName);
        Assert.Equal("Sales DW", model.OnPremisesDatabaseName);
        Assert.Equal(SemanticModelConnectionMode.Supported, model.ConnectionMode);
    }

    [Theory]
    [InlineData("asazure://westeurope.asazure.windows.net/sales")]
    [InlineData("link://sales.bravo.test/")]
    public void Parse_LiveConnectionToAzureAnalysisServices_ReturnsUnsupportedModelWithoutServer(string dataSource)
    {
        var member = $"\"onPremModelConnectionString\": \"Data Source={dataSource};Initial Catalog=Sales\"";

        var (models, _) = Parse([s_financeJson], [CreateSharedModelJson(FinanceId, CreateModelJson(SalesId, "Sales", member))]);

        var model = Assert.Single(models);
        Assert.Equal(SemanticModelAccess.AzureAnalysisServices, model.Access);
        Assert.Equal(SemanticModelConnectionMode.UnsupportedAzureAnalysisServices, model.ConnectionMode);
        Assert.Null(model.OnPremisesServerName);
        Assert.Null(model.OnPremisesDatabaseName);
    }

    [Fact]
    public void Parse_ModelInUnlistedWorkspace_SkipsAndCountsIt()
    {
        var budget = CreateSharedModelJson(
            "dddddddd-0000-0000-0000-000000000004",
            CreateModelJson("22222222-aaaa-bbbb-cccc-000000000002", "Budget"));

        var (models, skippedCount) = Parse([s_financeJson], [CreateSharedModelJson(FinanceId, CreateModelJson(SalesId, "Sales")), budget]);

        Assert.Equal("Sales", Assert.Single(models).Name);
        Assert.Equal(1, skippedCount);
    }

    [Theory]
    [InlineData("\"dbName\": \"\"")]
    [InlineData("\"displayName\": null")]
    public void Parse_ModelWithoutIdOrName_SkipsAndCountsIt(string member)
    {
        var (models, skippedCount) = Parse([s_financeJson], [CreateSharedModelJson(FinanceId, CreateModelJson(SalesId, "Sales", member))]);

        Assert.Empty(models);
        Assert.Equal(1, skippedCount);
    }

    // A workspace type, a capacity or any other value that the service adds later must not empty the list.
    [Fact]
    public void Parse_UnknownValues_ReturnsModelWithServiceOnlyAccess()
    {
        var workspace = CreateWorkspaceJson(FinanceId, "Finance", "FutureType", "FutureSku");
        var sharedModel = CreateSharedModelJson(
            FinanceId,
            CreateModelJson(SalesId, "Sales", "\"creatorUser\": 7"),
            workspaceType: 99,
            stage: 99);

        var (models, skippedCount) = Parse([workspace], [sharedModel, "42", "null", "{ \"model\": 1 }"]);

        var model = Assert.Single(models);
        Assert.Equal(3, skippedCount);
        Assert.Equal(SemanticModelAccess.ServiceOnly, model.Access);
        Assert.Equal(SemanticModelEndorsement.None, model.Endorsement);
        Assert.Null(model.Owner);
    }

    [Theory]
    [InlineData("{}", "[]")]
    [InlineData("[]", "{}")]
    [InlineData("null", "null")]
    public void Parse_ResponsesNotArrays_ReturnsNoModels(string workspaces, string sharedModels)
    {
        using var workspaceDocument = JsonDocument.Parse(workspaces);
        using var modelDocument = JsonDocument.Parse(sharedModels);

        var (models, skippedCount) = SemanticModelListParser.Parse(workspaceDocument.RootElement, modelDocument.RootElement);

        Assert.Empty(models);
        Assert.Equal(0, skippedCount);
    }

    internal static string CreateWorkspaceJson(string id, string name, string type, string capacitySku, string isSharedOnPremium = "false")
    {
        return $$"""
            { "id": "{{id}}", "name": "{{name}}", "type": "{{type}}", "capacitySku": "{{capacitySku}}", "isSharedOnPremium": {{isSharedOnPremium}} }
            """;
    }

    internal static string CreateSharedModelJson(
        string workspaceObjectId,
        string model,
        int workspaceType = 1,
        int stage = 0,
        string workspaceName = "Finance")
    {
        return $$"""
            {
              "modelId": 1,
              "workspaceObjectId": "{{workspaceObjectId}}",
              "workspaceName": "{{workspaceName}}",
              "workspaceType": {{workspaceType}},
              "permissions": 7,
              "model": {{model}},
              "galleryItem": { "stage": {{stage}} }
            }
            """;
    }

    /// <summary>
    /// Returns a model as the service describes it. <paramref name="member"/> is a JSON member, such as
    /// <c>"pushDataVersion": 1</c>, that replaces the default member with the same name or is added.
    /// </summary>
    internal static string CreateModelJson(string id, string name, string? member = null)
    {
        var members = new Dictionary<string, string>
        {
            ["id"] = "1",
            ["displayName"] = $"\"{name}\"",
            ["dbName"] = $"\"{id}\"",
            ["vsName"] = "\"sobe_wowvirtualserver\"",
            ["creatorUser"] = "{ \"givenName\": \"Ada\", \"familyName\": \"Lovelace\" }",
            ["pushDataVersion"] = "0",
            ["resourceName"] = "null",
            ["onPremModelConnectionString"] = "null",
        };
        if (member is not null)
        {
            var separator = member.IndexOf(':', StringComparison.Ordinal);
            members[member[..separator].Trim().Trim('"')] = member[(separator + 1)..].Trim();
        }

        var body = string.Join(", ", members.Select(pair => $"\"{pair.Key}\": {pair.Value}"));

        return $"{{ {body} }}";
    }

    private static (List<SemanticModel> Models, int SkippedCount) Parse(string[] workspaces, string[] sharedModels)
    {
        using var workspaceDocument = JsonDocument.Parse($"[{string.Join(", ", workspaces)}]");
        using var modelDocument = JsonDocument.Parse($"[{string.Join(", ", sharedModels)}]");

        return SemanticModelListParser.Parse(workspaceDocument.RootElement, modelDocument.RootElement);
    }
}
