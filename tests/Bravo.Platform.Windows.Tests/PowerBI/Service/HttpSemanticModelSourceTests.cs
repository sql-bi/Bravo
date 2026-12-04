using System;
using System.Linq;
using System.Net;
using System.Net.Http;
using System.Threading.Tasks;
using Bravo.Core.Errors;
using Bravo.Platform.Windows.PowerBI.Service;
using Microsoft.Extensions.Logging;
using Xunit;

namespace Bravo.Platform.Windows.Tests.PowerBI.Service;

public sealed class HttpSemanticModelSourceTests
{
    private const string FinanceId = "aaaaaaaa-0000-0000-0000-000000000001";

    // Text that appears only in a response body from the service. It must never end up in an error.
    private const string ResponseBodyMarker = "body-marker-7f3a";

    private static readonly string s_workspacesJson =
        $"[{SemanticModelMapperTests.CreateWorkspaceJson(FinanceId, "Finance", "Folder", "Premium")}]";

    private static readonly string s_salesJson =
        SemanticModelMapperTests.CreateModelJson("11111111-aaaa-bbbb-cccc-000000000001", "Sales");

    private static readonly string s_sharedModelsJson =
        $"[{SemanticModelMapperTests.CreateSharedModelJson(FinanceId, s_salesJson)}]";

    private readonly FakeServiceCredential _credential = new();
    private readonly RecordingLogger<HttpSemanticModelSource> _logger = new();

    [Fact]
    public async Task ListAsync_SignedInAccount_RequestsWorkspacesAndModelsFromTenantClusterWithToken()
    {
        var handler = new ServiceHandler(Respond);
        var source = CreateSource(handler);

        var models = await source.ListAsync(_credential.CreateSession(), TestContext.Current.CancellationToken);

        Assert.Equal("Sales", Assert.Single(models).Name);
        Assert.Equal(
            [
                "https://cluster.bravo.test/powerbi/databases/v201606/workspaces",
                "https://cluster.bravo.test/metadata/v201901/gallery/sharedDatasets",
            ],
            handler.Requests.Select(request => request.Address.AbsoluteUri));
        Assert.All(handler.Requests, request =>
        {
            Assert.Equal(HttpMethod.Get, request.Method);
            Assert.Equal($"Bearer {FakeServiceCredential.AccessToken}", request.Authorization);
        });
    }

    // The log record gives the number of models in the list and names none of them.
    [Fact]
    public async Task ListAsync_ModelsListed_LogsOneInformationRecord()
    {
        var source = CreateSource(new ServiceHandler(Respond));

        await source.ListAsync(_credential.CreateSession(), TestContext.Current.CancellationToken);

        Assert.Equal((LogLevel.Information, new EventId(1)), Assert.Single(_logger.Entries));
    }

    [Fact]
    public async Task ListAsync_TokenRequiresSignIn_ThrowsSignInRequiredWithoutSendingRequest()
    {
        _credential.TokenException = new BravoException(ErrorCode.SignInRequired, "The account must sign in again.");
        var handler = new ServiceHandler(Respond);

        var exception = await Assert.ThrowsAsync<BravoException>(
            () => CreateSource(handler).ListAsync(_credential.CreateSession(), TestContext.Current.CancellationToken));

        Assert.Same(_credential.TokenException, exception);
        Assert.Empty(handler.Requests);
    }

    [Theory]
    [InlineData(HttpStatusCode.Unauthorized)]
    [InlineData(HttpStatusCode.InternalServerError)]
    public async Task ListAsync_UnexpectedStatus_ThrowsServiceRequestFailedWithoutBodyOrToken(HttpStatusCode status)
    {
        var source = CreateSource(new ServiceHandler(_ => ServiceHandler.Json($"\"{ResponseBodyMarker}\"", status)));

        var exception = await Assert.ThrowsAsync<BravoException>(
            () => source.ListAsync(_credential.CreateSession(), TestContext.Current.CancellationToken));

        Assert.Equal(ErrorCode.ServiceRequestFailed, exception.Code);
        Assert.DoesNotContain(ResponseBodyMarker, exception.ToString(), StringComparison.Ordinal);
        Assert.DoesNotContain(FakeServiceCredential.AccessToken, exception.ToString(), StringComparison.Ordinal);
    }

    // A member whose JSON type differs from its contract type fails the whole list. The error names the member's
    // path and never its value.
    [Theory]
    [InlineData("{}", "[]", "$")]
    [InlineData("[]", """[ { "model": { "dbName": 5 } } ]""", "$[0].model.dbName")]
    [InlineData("[]", """[ { "workspaceType": "body-marker-7f3a" } ]""", "$[0].workspaceType")]
    public async Task ListAsync_ResponseDoesNotMatchContract_ThrowsServiceRequestFailedWithPathAndWithoutBody(
        string workspaces,
        string sharedModels,
        string path)
    {
        var source = CreateSource(new ServiceHandler(request => ServiceHandler.Json(IsWorkspacesRequest(request) ? workspaces : sharedModels)));

        var exception = await Assert.ThrowsAsync<BravoException>(
            () => source.ListAsync(_credential.CreateSession(), TestContext.Current.CancellationToken));

        Assert.Equal(ErrorCode.ServiceRequestFailed, exception.Code);
        Assert.EndsWith($"at {path}.", exception.Message, StringComparison.Ordinal);
        Assert.DoesNotContain(ResponseBodyMarker, exception.ToString(), StringComparison.Ordinal);
    }

    [Fact]
    public async Task ListAsync_ResponsesAreJsonNull_ReturnsEmptyList()
    {
        var source = CreateSource(new ServiceHandler(_ => ServiceHandler.Json("null")));

        var models = await source.ListAsync(_credential.CreateSession(), TestContext.Current.CancellationToken);

        Assert.Empty(models);
    }

    [Fact]
    public async Task ListAsync_HttpClientThrowsBravoException_RethrowsIt()
    {
        var cause = new BravoException(ErrorCode.ServerUnreachable, "The server cannot be reached.");
        var source = CreateSource(new ServiceHandler(_ => throw cause));

        var exception = await Assert.ThrowsAsync<BravoException>(
            () => source.ListAsync(_credential.CreateSession(), TestContext.Current.CancellationToken));

        Assert.Same(cause, exception);
    }

    private static HttpResponseMessage Respond(HttpRequestMessage request)
    {
        return ServiceHandler.Json(IsWorkspacesRequest(request) ? s_workspacesJson : s_sharedModelsJson);
    }

    private static bool IsWorkspacesRequest(HttpRequestMessage request)
    {
        return request.RequestUri is { } url && url.AbsolutePath.EndsWith("/workspaces", StringComparison.Ordinal);
    }

    private HttpSemanticModelSource CreateSource(ServiceHandler handler)
    {
        return new HttpSemanticModelSource(new HttpClient(handler), _logger);
    }
}
