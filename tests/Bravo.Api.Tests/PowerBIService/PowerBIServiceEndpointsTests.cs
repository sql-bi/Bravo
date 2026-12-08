using System;
using System.Net;
using System.Net.Http;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using Bravo.Core.Errors;
using Bravo.Core.PowerBIService;
using NSubstitute;
using NSubstitute.ExceptionExtensions;
using Xunit;

namespace Bravo.Api.Tests.PowerBIService;

public sealed class PowerBIServiceEndpointsTests
{
    private const string DiscoverRoute = "/power-bi/service/environments/discover";
    private const string SignInRoute = "/power-bi/service/account/sign-in";
    private const string SignInSilentlyRoute = "/power-bi/service/account/sign-in-silently";
    private const string SignOutRoute = "/power-bi/service/account/sign-out";
    private const string PictureRoute = "/power-bi/service/account/picture";
    private const string SemanticModelsRoute = "/power-bi/service/semantic-models";

    private const string Email = "user@bravo.test";
    private const string SignInBody = """{ "email": "user@bravo.test", "environmentName": "GlobalCloud" }""";
    private const string SignedInResponse = """
        { "account": { "id": "account-id", "userPrincipalName": "user@bravo.test", "displayName": "Test User" } }
        """;

    private static readonly PowerBIEnvironment s_environment = new()
    {
        Name = "GlobalCloud",
        Description = "Power BI",
        Authority = new Uri("https://login.bravo.test/common/"),
        ClientId = "11111111-2222-3333-4444-555555555555",
        Resource = "https://analysis.bravo.test/powerbi/api",
        ServiceAddress = new Uri("https://api.bravo.test/"),
    };

    // The authority, the client ID, and the addresses of an environment stay in the host.
    [Fact]
    public async Task DiscoverServiceEnvironments_AccountInTwoClouds_ReturnsTheNameAndTheDescriptionOfEach()
    {
        await using var api = await TestApi.StartAsync();
        var government = s_environment with { Name = "USGovCloud", Description = "Power BI for US Government" };
        api.PowerBIGlobalServiceClient.DiscoverEnvironmentsAsync(Email, Arg.Any<CancellationToken>())
            .Returns([s_environment, government]);

        using var response = await PostAsync(api, DiscoverRoute, """{ "email": "user@bravo.test" }""");

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        JsonAssert.Equal(
            """
            [
              { "name": "GlobalCloud", "description": "Power BI" },
              { "name": "USGovCloud", "description": "Power BI for US Government" }
            ]
            """,
            await response.ReadJsonAsync());
    }

    [Fact]
    public async Task DiscoverServiceEnvironments_UnknownAccount_ReturnsAnEmptyArray()
    {
        await using var api = await TestApi.StartAsync();
        api.PowerBIGlobalServiceClient.DiscoverEnvironmentsAsync(Email, Arg.Any<CancellationToken>())
            .Returns([]);

        using var response = await PostAsync(api, DiscoverRoute, """{ "email": "user@bravo.test" }""");

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        JsonAssert.Equal("[]", await response.ReadJsonAsync());
    }

    [Fact]
    public async Task DiscoverServiceEnvironments_ServiceFails_Returns409WithItsCodeAndSendsNoTelemetry()
    {
        await using var api = await TestApi.StartAsync();
        api.PowerBIGlobalServiceClient.DiscoverEnvironmentsAsync(Email, Arg.Any<CancellationToken>())
            .ThrowsAsync(new BravoException(ErrorCode.ServiceRequestFailed, "The Power BI service returned status 500."));

        using var response = await PostAsync(api, DiscoverRoute, """{ "email": "user@bravo.test" }""");

        Assert.Equal(HttpStatusCode.Conflict, response.StatusCode);
        Assert.Equal(nameof(ErrorCode.ServiceRequestFailed), await response.ReadProblemCodeAsync());
        api.Telemetry.DidNotReceiveWithAnyArgs().TrackException(default!);
    }

    [Theory]
    [InlineData("""{ "email": "not-an-email-address" }""")]
    [InlineData("""{ "email": "" }""")]
    [InlineData("{}")]
    public async Task DiscoverServiceEnvironments_InvalidBody_Returns400WithoutARequest(string body)
    {
        await using var api = await TestApi.StartAsync();

        using var response = await PostAsync(api, DiscoverRoute, body);

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        Assert.Empty(api.PowerBIGlobalServiceClient.ReceivedCalls());
    }

    [Fact]
    public async Task SignIn_AccountSignsIn_ReturnsTheAccount()
    {
        await using var api = await TestApi.StartAsync();
        SetUpKnownAccount(api);
        SetUpSignIn(api, CreateCredential());

        using var response = await PostAsync(api, SignInRoute, SignInBody);

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        JsonAssert.Equal(SignedInResponse, await response.ReadJsonAsync());
    }

    [Fact]
    public async Task SignIn_UserClosesTheWindow_ReturnsNoAccount()
    {
        await using var api = await TestApi.StartAsync();
        SetUpKnownAccount(api);
        SetUpSignIn(api, null);

        using var response = await PostAsync(api, SignInRoute, SignInBody);

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        JsonAssert.Equal("{}", await response.ReadJsonAsync());
        using var models = await api.Client.GetAsync(SemanticModelsRoute, TestContext.Current.CancellationToken);
        Assert.Equal(nameof(ErrorCode.SignInRequired), await models.ReadProblemCodeAsync());
    }

    // A sign-in request can only name an environment, which must be one that the Power BI service returns for the
    // account.
    [Fact]
    public async Task SignIn_EnvironmentThatTheAccountDoesNotHave_Returns409WithoutSigningIn()
    {
        await using var api = await TestApi.StartAsync();
        SetUpKnownAccount(api);

        using var response = await PostAsync(api, SignInRoute, """{ "email": "user@bravo.test", "environmentName": "AnotherCloud" }""");

        Assert.Equal(HttpStatusCode.Conflict, response.StatusCode);
        Assert.Equal(nameof(ErrorCode.SignInFailed), await response.ReadProblemCodeAsync());
        Assert.Empty(api.EntraSignInClient.ReceivedCalls());
    }

    [Theory]
    [MemberData(nameof(SignInRoutesWithInvalidBodies))]
    public async Task SignIn_InvalidBody_Returns400WithoutARequest(string route, string body)
    {
        await using var api = await TestApi.StartAsync();

        using var response = await PostAsync(api, route, body);

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        Assert.Empty(api.PowerBIGlobalServiceClient.ReceivedCalls());
        Assert.Empty(api.EntraSignInClient.ReceivedCalls());
    }

    public static TheoryData<string, string> SignInRoutesWithInvalidBodies()
    {
        string[] bodies =
        [
            """{ "email": "", "environmentName": "GlobalCloud" }""",
            """{ "email": "not-an-email-address", "environmentName": "GlobalCloud" }""",
            """{ "email": "user@bravo.test", "environmentName": "" }""",
            """{ "environmentName": "GlobalCloud" }""",
            """{ "email": "user@bravo.test" }""",
        ];

        var data = new TheoryData<string, string>();
        foreach (var body in bodies)
        {
            data.Add(SignInRoute, body);
            data.Add(SignInSilentlyRoute, body);
        }

        return data;
    }

    [Fact]
    public async Task SignInSilently_TokensInTheCache_ReturnsTheAccount()
    {
        await using var api = await TestApi.StartAsync();
        SetUpKnownAccount(api);
        SetUpSilentSignIn(api, CreateCredential());

        using var response = await PostAsync(api, SignInSilentlyRoute, SignInBody);

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        JsonAssert.Equal(SignedInResponse, await response.ReadJsonAsync());
    }

    [Fact]
    public async Task SignOut_SignedIn_SignsOutAndReturns204()
    {
        await using var api = await TestApi.StartAsync();
        await SignInAsync(api);

        using var response = await api.Client.PostAsync(SignOutRoute, content: null, TestContext.Current.CancellationToken);

        Assert.Equal(HttpStatusCode.NoContent, response.StatusCode);
        await api.EntraSignInClient.Received(1).SignOutAsync(s_environment, SignInMethod.Broker, Arg.Any<CancellationToken>());
        using var models = await api.Client.GetAsync(SemanticModelsRoute, TestContext.Current.CancellationToken);
        Assert.Equal(nameof(ErrorCode.SignInRequired), await models.ReadProblemCodeAsync());
    }

    [Fact]
    public async Task SignOut_NotSignedIn_Returns204()
    {
        await using var api = await TestApi.StartAsync();

        using var response = await api.Client.PostAsync(SignOutRoute, content: null, TestContext.Current.CancellationToken);

        Assert.Equal(HttpStatusCode.NoContent, response.StatusCode);
        Assert.Empty(api.EntraSignInClient.ReceivedCalls());
    }

    [Theory]
    [InlineData("data:image/png;base64,iVBORw0KGgo=", """{ "picture": "data:image/png;base64,iVBORw0KGgo=" }""")]
    [InlineData(null, "{}")]
    public async Task GetAccountPicture_SignedIn_ReturnsThePictureIfTheAccountHasOne(string? picture, string expected)
    {
        await using var api = await TestApi.StartAsync();
        await SignInAsync(api);
        api.PowerBIGlobalServiceClient.GetAccountPictureAsync(Arg.Any<PowerBIProfile>(), Arg.Any<CancellationToken>()).Returns(picture);

        using var response = await api.Client.GetAsync(PictureRoute, TestContext.Current.CancellationToken);

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        JsonAssert.Equal(expected, await response.ReadJsonAsync());
    }

    [Theory]
    [InlineData(PictureRoute)]
    [InlineData(SemanticModelsRoute)]
    public async Task RouteThatNeedsAnAccount_NotSignedIn_Returns409SignInRequiredWithoutARequest(string route)
    {
        await using var api = await TestApi.StartAsync();

        using var response = await api.Client.GetAsync(route, TestContext.Current.CancellationToken);

        Assert.Equal(HttpStatusCode.Conflict, response.StatusCode);
        Assert.Equal(nameof(ErrorCode.SignInRequired), await response.ReadProblemCodeAsync());
        Assert.Empty(api.PowerBIGlobalServiceClient.ReceivedCalls());
        Assert.Empty(api.SemanticModelSource.ReceivedCalls());
    }

    // A member without a value is omitted, the enums are written as their names, and the server of a model stays
    // in the host.
    [Fact]
    public async Task ListSemanticModels_ModelsOfEveryKind_ReturnsTheirMembersWithoutAServer()
    {
        await using var api = await TestApi.StartAsync();
        await SignInAsync(api);
        SemanticModel[] models =
        [
            new()
            {
                Id = "11111111-aaaa-bbbb-cccc-000000000001",
                Name = "Sales",
                WorkspaceName = "Finance",
                Owner = "Ada Lovelace",
                Endorsement = SemanticModelEndorsement.Certified,
                Access = SemanticModelAccess.XmlaEndpoint,
            },
            new()
            {
                Id = "11111111-aaaa-bbbb-cccc-000000000002",
                Name = "Budget",
                Endorsement = SemanticModelEndorsement.Promoted,
                Access = SemanticModelAccess.OnPremisesAnalysisServices,
                OnPremisesServerName = "ssas.bravo.test",
                OnPremisesDatabaseName = "Budget",
            },
            new()
            {
                Id = "11111111-aaaa-bbbb-cccc-000000000003",
                Name = "Forecast",
                Endorsement = SemanticModelEndorsement.None,
                Access = SemanticModelAccess.AzureAnalysisServices,
            },
        ];
        api.SemanticModelSource.GetSemanticModelsAsync(Arg.Any<PowerBIProfile>(), Arg.Any<CancellationToken>())
            .Returns(models);

        using var response = await api.Client.GetAsync(SemanticModelsRoute, TestContext.Current.CancellationToken);

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        JsonAssert.Equal(
            """
            [
              {
                "id": "11111111-aaaa-bbbb-cccc-000000000001",
                "name": "Sales",
                "workspaceName": "Finance",
                "owner": "Ada Lovelace",
                "endorsement": "Certified",
                "connectionMode": "Supported"
              },
              {
                "id": "11111111-aaaa-bbbb-cccc-000000000002",
                "name": "Budget",
                "endorsement": "Promoted",
                "connectionMode": "Supported"
              },
              {
                "id": "11111111-aaaa-bbbb-cccc-000000000003",
                "name": "Forecast",
                "endorsement": "None",
                "connectionMode": "UnsupportedAzureAnalysisServices"
              }
            ]
            """,
            await response.ReadJsonAsync());
    }

    [Fact]
    public async Task ListSemanticModels_ServiceFails_Returns409WithItsCodeAndSendsNoTelemetry()
    {
        await using var api = await TestApi.StartAsync();
        await SignInAsync(api);
        api.SemanticModelSource.GetSemanticModelsAsync(Arg.Any<PowerBIProfile>(), Arg.Any<CancellationToken>())
            .ThrowsAsync(new BravoException(ErrorCode.ServiceRequestFailed, "The Power BI service returned status 500."));

        using var response = await api.Client.GetAsync(SemanticModelsRoute, TestContext.Current.CancellationToken);

        Assert.Equal(HttpStatusCode.Conflict, response.StatusCode);
        Assert.Equal(nameof(ErrorCode.ServiceRequestFailed), await response.ReadProblemCodeAsync());
        api.Telemetry.DidNotReceiveWithAnyArgs().TrackException(default!);
    }

    // The web UI reads the list again to see the models that were published or shared since the last read.
    [Fact]
    public async Task ListSemanticModels_RequestedTwice_ReadsTheListFromTheServiceEachTime()
    {
        await using var api = await TestApi.StartAsync();
        await SignInAsync(api);
        api.SemanticModelSource.GetSemanticModelsAsync(Arg.Any<PowerBIProfile>(), Arg.Any<CancellationToken>())
            .Returns([]);

        using var first = await api.Client.GetAsync(SemanticModelsRoute, TestContext.Current.CancellationToken);
        using var second = await api.Client.GetAsync(SemanticModelsRoute, TestContext.Current.CancellationToken);

        await api.SemanticModelSource.Received(2).GetSemanticModelsAsync(Arg.Any<PowerBIProfile>(), Arg.Any<CancellationToken>());
    }

    private static void SetUpKnownAccount(TestApi api)
    {
        api.PowerBIGlobalServiceClient.DiscoverEnvironmentsAsync(Email, Arg.Any<CancellationToken>())
            .Returns([s_environment]);
        api.PowerBIGlobalServiceClient.GetClusterAddressAsync(s_environment, Arg.Any<PowerBIAccessToken>(), Arg.Any<CancellationToken>())
            .Returns(new Uri("https://cluster.bravo.test/"));
    }

    private static void SetUpSignIn(TestApi api, IPowerBICredential? credential)
    {
        api.EntraSignInClient.SignInAsync(s_environment, Email, Arg.Any<SignInMethod>(), Arg.Any<CancellationToken>())
            .Returns(credential);
    }

    private static void SetUpSilentSignIn(TestApi api, IPowerBICredential? credential)
    {
        api.EntraSignInClient.SignInSilentlyAsync(s_environment, Email, Arg.Any<SignInMethod>(), Arg.Any<CancellationToken>())
            .Returns(credential);
    }

    private static IPowerBICredential CreateCredential()
    {
        var credential = Substitute.For<IPowerBICredential>();
        credential.Account.Returns(new SignedInAccount { Id = "account-id", UserPrincipalName = Email, DisplayName = "Test User" });
        credential.GetAccessTokenAsync(Arg.Any<CancellationToken>()).Returns(new PowerBIAccessToken("test-access-token", DateTimeOffset.MaxValue));

        return credential;
    }

    // Signs an account in through the silent route, as the web UI does at startup.
    private static async Task SignInAsync(TestApi api)
    {
        SetUpKnownAccount(api);
        SetUpSilentSignIn(api, CreateCredential());

        using var response = await PostAsync(api, SignInSilentlyRoute, SignInBody);
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
    }

    private static async Task<HttpResponseMessage> PostAsync(TestApi api, string route, string body)
    {
        using var content = new StringContent(body, Encoding.UTF8, "application/json");

        return await api.Client.PostAsync(route, content, TestContext.Current.CancellationToken);
    }
}
