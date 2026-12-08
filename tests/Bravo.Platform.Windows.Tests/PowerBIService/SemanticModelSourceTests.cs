using System;
using System.Collections.Generic;
using System.Linq;
using System.Net;
using System.Net.Http;
using System.Threading;
using System.Threading.Tasks;
using Bravo.Core.Errors;
using Bravo.Core.PowerBIService;
using Bravo.Platform.Windows.PowerBIService;
using Microsoft.Extensions.Logging;
using NSubstitute;
using NSubstitute.ExceptionExtensions;
using Xunit;

namespace Bravo.Platform.Windows.Tests.PowerBIService;

// The responses are written the way the service returns them: the type and the capacity of a workspace are names,
// and the workspace type and the endorsement stage of a model are numbers.
public sealed class SemanticModelSourceTests
{
    private const string WorkspacesPath = "/powerbi/databases/v201606/workspaces";
    private const string SharedModelsPath = "/metadata/v201901/gallery/sharedDatasets";
    private const string FinanceId = "aaaaaaaa-0000-0000-0000-000000000001";
    private const string SalesId = "11111111-aaaa-bbbb-cccc-000000000001";

    // Text that appears only in the body of a response. It must never reach an error message.
    private const string ResponseBodyMarker = "body-marker-7f3a";

    private static readonly string s_financeJson = CreateWorkspaceJson(FinanceId, "Finance", "Folder", "Premium");

    private readonly RecordingLogger<SemanticModelSource> _logger = new();

    [Fact]
    public async Task GetSemanticModelsAsync_SignedInAccount_RequestsBothListsFromTheClusterWithItsToken()
    {
        var service = CreateService([s_financeJson], [CreateSharedModelJson(FinanceId, CreateModelJson(SalesId, "Sales"))]);

        await GetSemanticModelsAsync(service);

        Assert.Equal(
            [
                "https://cluster.bravo.test/metadata/v201901/gallery/sharedDatasets",
                "https://cluster.bravo.test/powerbi/databases/v201606/workspaces",
            ],
            service.Requests.Select(request => request.Uri.AbsoluteUri).Order());
        Assert.All(service.Requests, request =>
        {
            Assert.Equal(HttpMethod.Get, request.Method);
            Assert.Equal("Bearer test-access-token", request.Authorization);
        });
    }

    [Fact]
    public async Task GetSemanticModelsAsync_ModelInAWorkspaceOnADedicatedCapacity_HasItsNamesAndOwnerAndTheXmlaEndpoint()
    {
        var sharedModel = CreateSharedModelJson(FinanceId.ToUpperInvariant(), CreateModelJson(SalesId, "Sales"), stage: "2");

        var model = Assert.Single(await GetSemanticModelsAsync([s_financeJson], [sharedModel]));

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
    public async Task GetSemanticModelsAsync_GalleryStage_IsTheEndorsement(string stage, SemanticModelEndorsement expected)
    {
        var sharedModel = CreateSharedModelJson(FinanceId, CreateModelJson(SalesId, "Sales"), stage: stage);

        var model = Assert.Single(await GetSemanticModelsAsync([s_financeJson], [sharedModel]));

        Assert.Equal(expected, model.Endorsement);
    }

    [Theory]
    [InlineData("Shared", "false")]
    [InlineData("Premium", "true")]
    [InlineData("FutureSku", "false")]
    public async Task GetSemanticModelsAsync_WorkspaceWithoutADedicatedCapacity_IsServiceOnly(string capacitySku, string isSharedOnPremium)
    {
        var workspace = CreateWorkspaceJson(FinanceId, "Finance", "Folder", capacitySku, isSharedOnPremium);

        var model = Assert.Single(await GetSemanticModelsAsync([workspace], [CreateSharedModelJson(FinanceId, CreateModelJson(SalesId, "Sales"))]));

        Assert.Equal(SemanticModelAccess.ServiceOnly, model.Access);
    }

    // The two responses identify the personal workspace differently, so it's joined by the workspace type, and its
    // name comes from the model list.
    [Fact]
    public async Task GetSemanticModelsAsync_ModelInThePersonalWorkspace_IsJoinedByTheWorkspaceTypeAndIsServiceOnly()
    {
        var personalWorkspace = CreateWorkspaceJson("bbbbbbbb-0000-0000-0000-000000000002", string.Empty, "User", "Premium");
        var sharedModel = CreateSharedModelJson(
            "cccccccc-0000-0000-0000-000000000003",
            CreateModelJson(SalesId, "Sales"),
            workspaceType: 3,
            workspaceName: "My workspace");

        var model = Assert.Single(await GetSemanticModelsAsync([s_financeJson, personalWorkspace], [sharedModel]));

        Assert.Equal("My workspace", model.WorkspaceName);
        Assert.Equal(SemanticModelAccess.ServiceOnly, model.Access);
    }

    [Theory]
    [InlineData("\"pushDataVersion\": 1")]
    [InlineData("\"resourceName\": \"ExcelModelResource\"")]
    public async Task GetSemanticModelsAsync_PushModelOrExcelWorkbook_IsServiceOnly(string member)
    {
        var sharedModel = CreateSharedModelJson(FinanceId, CreateModelJson(SalesId, "Sales", member));

        var model = Assert.Single(await GetSemanticModelsAsync([s_financeJson], [sharedModel]));

        Assert.Equal(SemanticModelAccess.ServiceOnly, model.Access);
    }

    // Anything else in the connection string, such as credentials, must never reach a connection that the
    // application makes.
    [Fact]
    public async Task GetSemanticModelsAsync_LiveConnectionToAnOnPremisesServer_KeepsOnlyTheServerAndTheDatabase()
    {
        var member = "\"onPremModelConnectionString\": \"Data Source=ssas.bravo.test;Initial Catalog='Sales; DW';Password=secret\"";

        var model = Assert.Single(await GetSemanticModelsAsync(
            [s_financeJson],
            [CreateSharedModelJson(FinanceId, CreateModelJson(SalesId, "Sales", member))]));

        Assert.Equal(SemanticModelAccess.OnPremisesAnalysisServices, model.Access);
        Assert.Equal("ssas.bravo.test", model.OnPremisesServerName);
        Assert.Equal("Sales; DW", model.OnPremisesDatabaseName);
        Assert.Equal(SemanticModelConnectionMode.Supported, model.ConnectionMode);
    }

    [Theory]
    [InlineData("asazure://westeurope.asazure.windows.net/sales")]
    [InlineData("LINK://sales.bravo.test/")]
    public async Task GetSemanticModelsAsync_LiveConnectionToAzureAnalysisServices_IsUnsupportedWithoutAServer(string dataSource)
    {
        var member = $"\"onPremModelConnectionString\": \"Data Source={dataSource};Initial Catalog=Sales\"";

        var model = Assert.Single(await GetSemanticModelsAsync(
            [s_financeJson],
            [CreateSharedModelJson(FinanceId, CreateModelJson(SalesId, "Sales", member))]));

        Assert.Equal(SemanticModelAccess.AzureAnalysisServices, model.Access);
        Assert.Equal(SemanticModelConnectionMode.UnsupportedAzureAnalysisServices, model.ConnectionMode);
        Assert.Null(model.OnPremisesServerName);
        Assert.Null(model.OnPremisesDatabaseName);
    }

    // A live connection without a server that the application can connect to is treated like any other model of
    // its workspace.
    [Theory]
    [InlineData("Initial Catalog=Sales")]
    [InlineData("Data Source= ;Initial Catalog=Sales")]
    [InlineData("not a connection string")]
    public async Task GetSemanticModelsAsync_ConnectionStringWithoutAServer_IsNotALiveConnection(string connectionString)
    {
        var member = $"\"onPremModelConnectionString\": \"{connectionString}\"";

        var model = Assert.Single(await GetSemanticModelsAsync(
            [s_financeJson],
            [CreateSharedModelJson(FinanceId, CreateModelJson(SalesId, "Sales", member))]));

        Assert.Equal(SemanticModelAccess.XmlaEndpoint, model.Access);
        Assert.Null(model.OnPremisesServerName);
    }

    [Theory]
    [InlineData("""{ "workspaceObjectId": "dddddddd-0000-0000-0000-000000000004", "workspaceType": 1, "model": { "dbName": "id", "displayName": "Budget" } }""")]
    [InlineData("""{ "workspaceObjectId": "aaaaaaaa-0000-0000-0000-000000000001", "workspaceType": 1, "model": { "dbName": "", "displayName": "Budget" } }""")]
    [InlineData("""{ "workspaceObjectId": "aaaaaaaa-0000-0000-0000-000000000001", "workspaceType": 1, "model": { "dbName": "id", "displayName": null } }""")]
    [InlineData("""{ "workspaceObjectId": "aaaaaaaa-0000-0000-0000-000000000001", "workspaceType": 1, "model": null }""")]
    [InlineData("""{ "workspaceObjectId": "aaaaaaaa-0000-0000-0000-000000000001", "workspaceType": 1, "modelId": 1 }""")]
    public async Task GetSemanticModelsAsync_ModelWithoutAListedWorkspaceAnIdOrAName_IsSkippedAndCounted(string sharedModel)
    {
        var models = await GetSemanticModelsAsync(
            [s_financeJson],
            [CreateSharedModelJson(FinanceId, CreateModelJson(SalesId, "Sales")), sharedModel]);

        Assert.Equal("Sales", Assert.Single(models).Name);
        var record = Assert.Single(_logger.Records);
        Assert.Equal(LogLevel.Information, record.Level);
        Assert.Contains("Listed 1 semantic models", record.Message, StringComparison.Ordinal);
        Assert.Contains("skipped 1 ", record.Message, StringComparison.Ordinal);
        Assert.DoesNotContain("Budget", record.Message, StringComparison.Ordinal);
    }

    // A kind of workspace or capacity, or an endorsement stage, that the service adds later must not empty the list.
    [Fact]
    public async Task GetSemanticModelsAsync_UnknownWorkspaceTypeCapacityAndStage_KeepTheModel()
    {
        var workspace = CreateWorkspaceJson(FinanceId, "Finance", "FutureType", "FutureSku");
        var sharedModel = CreateSharedModelJson(
            FinanceId,
            CreateModelJson(SalesId, "Sales", "\"creatorUser\": null"),
            workspaceType: 99,
            stage: "99");

        var model = Assert.Single(await GetSemanticModelsAsync([workspace], [sharedModel]));

        Assert.Equal(SemanticModelAccess.ServiceOnly, model.Access);
        Assert.Equal(SemanticModelEndorsement.None, model.Endorsement);
        Assert.Null(model.Owner);
    }

    [Fact]
    public async Task GetSemanticModelsAsync_ElementsThatAreJsonNull_AreSkipped()
    {
        var models = await GetSemanticModelsAsync(
            ["null", s_financeJson],
            ["null", CreateSharedModelJson(FinanceId, CreateModelJson(SalesId, "Sales"))]);

        Assert.Equal("Sales", Assert.Single(models).Name);
    }

    [Fact]
    public async Task GetSemanticModelsAsync_ResponsesThatAreJsonNull_ReturnsAnEmptyList()
    {
        var service = new TestPowerBIService(_ => TestPowerBIService.Json("null"));

        Assert.Empty(await GetSemanticModelsAsync(service));
    }

    [Fact]
    public async Task GetSemanticModelsAsync_AccountMustSignInAgain_ThrowsSignInRequiredWithoutARequest()
    {
        var service = new TestPowerBIService(_ => throw new InvalidOperationException("No request is expected."));
        var credential = Substitute.For<IPowerBICredential>();
        credential.GetAccessTokenAsync(Arg.Any<CancellationToken>())
            .ThrowsAsync(new BravoException(ErrorCode.SignInRequired, "The account must sign in again."));

        var exception = await Assert.ThrowsAsync<BravoException>(() => GetSemanticModelsAsync(service, credential));

        Assert.Equal(ErrorCode.SignInRequired, exception.Code);
        Assert.Empty(service.Requests);
    }

    [Theory]
    [InlineData(HttpStatusCode.Unauthorized)]
    [InlineData(HttpStatusCode.InternalServerError)]
    public async Task GetSemanticModelsAsync_UnexpectedStatus_ThrowsServiceRequestFailedWithoutTheBodyOrTheToken(HttpStatusCode status)
    {
        var service = new TestPowerBIService(_ => TestPowerBIService.Json($"\"{ResponseBodyMarker}\"", status));

        var exception = await Assert.ThrowsAsync<BravoException>(() => GetSemanticModelsAsync(service));

        Assert.Equal(ErrorCode.ServiceRequestFailed, exception.Code);
        Assert.DoesNotContain(ResponseBodyMarker, exception.ToString(), StringComparison.Ordinal);
        Assert.DoesNotContain("test-access-token", exception.ToString(), StringComparison.Ordinal);
    }

    [Fact]
    public async Task GetSemanticModelsAsync_MemberOfAnotherJsonType_ThrowsServiceRequestFailedWithItsPathOnly()
    {
        var sharedModel = CreateSharedModelJson(FinanceId, CreateModelJson(SalesId, "Sales"))
            .Replace("\"workspaceType\": 1", $"\"workspaceType\": \"{ResponseBodyMarker}\"", StringComparison.Ordinal);

        var exception = await Assert.ThrowsAsync<BravoException>(() => GetSemanticModelsAsync([s_financeJson], [sharedModel]));

        Assert.Equal(ErrorCode.ServiceRequestFailed, exception.Code);
        Assert.EndsWith("at $[0].workspaceType.", exception.Message, StringComparison.Ordinal);
        Assert.DoesNotContain(ResponseBodyMarker, exception.ToString(), StringComparison.Ordinal);
    }

    private static string CreateWorkspaceJson(string id, string name, string type, string capacitySku, string isSharedOnPremium = "false")
    {
        return $$"""
            { "id": "{{id}}", "name": "{{name}}", "type": "{{type}}", "capacitySku": "{{capacitySku}}", "isSharedOnPremium": {{isSharedOnPremium}} }
            """;
    }

    private static string CreateSharedModelJson(
        string workspaceObjectId,
        string model,
        int workspaceType = 1,
        string stage = "0",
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
    private static string CreateModelJson(string id, string name, string? member = null)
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
            ["LastRefreshTime"] = "\"2026-12-01T10:00:00Z\"",
            ["lastRefreshTime"] = "\"2026-12-01T10:00:00Z\"",
        };
        if (member is not null)
        {
            var separator = member.IndexOf(':', StringComparison.Ordinal);
            members[member[..separator].Trim().Trim('"')] = member[(separator + 1)..].Trim();
        }

        var body = string.Join(", ", members.Select(pair => $"\"{pair.Key}\": {pair.Value}"));

        return $"{{ {body} }}";
    }

    private static TestPowerBIService CreateService(string[] workspaces, string[] sharedModels)
    {
        return new TestPowerBIService(request => request.RequestUri!.AbsolutePath switch
        {
            WorkspacesPath => TestPowerBIService.Json($"[{string.Join(", ", workspaces)}]"),
            SharedModelsPath => TestPowerBIService.Json($"[{string.Join(", ", sharedModels)}]"),
            _ => TestPowerBIService.Status(HttpStatusCode.NotFound),
        });
    }

    private Task<IReadOnlyList<SemanticModel>> GetSemanticModelsAsync(string[] workspaces, string[] sharedModels)
    {
        return GetSemanticModelsAsync(CreateService(workspaces, sharedModels));
    }

    private Task<IReadOnlyList<SemanticModel>> GetSemanticModelsAsync(TestPowerBIService service, IPowerBICredential? credential = null)
    {
        var source = new SemanticModelSource(new HttpClient(service), _logger);

        return source.GetSemanticModelsAsync(TestPowerBIService.CreateProfile(credential), TestContext.Current.CancellationToken);
    }
}
