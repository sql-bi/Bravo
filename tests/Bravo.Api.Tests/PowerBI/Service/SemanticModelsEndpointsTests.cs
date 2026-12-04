using System.Collections.Generic;
using System.Net;
using System.Threading;
using System.Threading.Tasks;
using Bravo.Core.Errors;
using Bravo.Core.PowerBI.Service;
using NSubstitute;
using NSubstitute.ExceptionExtensions;
using Xunit;

namespace Bravo.Api.Tests.PowerBI.Service;

public sealed class SemanticModelsEndpointsTests
{
    private const string Route = "/power-bi/service/semantic-models";

    // The JSON omits members that have no value, writes the endorsement and the connection mode as enum names,
    // and never includes the server of a live connection.
    [Fact]
    public async Task ListSemanticModels_ModelsOfEveryAccessKind_OmitsEmptyMembersAndServerNames()
    {
        await using var api = await TestApi.StartAsync();
        SemanticModel[] models =
        [
            new()
            {
                Id = "8f3c1d2e-0000-4000-8000-000000000001",
                Name = "Sales",
                WorkspaceName = "Finance",
                Owner = "Ada Lovelace",
                Endorsement = SemanticModelEndorsement.Certified,
                Access = SemanticModelAccess.XmlaEndpoint,
            },
            new()
            {
                Id = "8f3c1d2e-0000-4000-8000-000000000002",
                Name = "Personal",
                Endorsement = SemanticModelEndorsement.None,
                Access = SemanticModelAccess.ServiceOnly,
            },
            new()
            {
                Id = "8f3c1d2e-0000-4000-8000-000000000003",
                Name = "Live",
                WorkspaceName = "Finance",
                Endorsement = SemanticModelEndorsement.Promoted,
                Access = SemanticModelAccess.OnPremisesAnalysisServices,
                OnPremisesServerName = "ssas01",
                OnPremisesDatabaseName = "Sales",
            },
            new()
            {
                Id = "8f3c1d2e-0000-4000-8000-000000000004",
                Name = "Azure",
                WorkspaceName = "Finance",
                Endorsement = SemanticModelEndorsement.None,
                Access = SemanticModelAccess.AzureAnalysisServices,
            },
        ];
        await TestServiceAccount.SignInAsync(api);
        SetUpModels(api, models);

        using var response = await api.Client.GetAsync(Route, TestContext.Current.CancellationToken);

        var expected = """
            [
              {
                "id": "8f3c1d2e-0000-4000-8000-000000000001",
                "name": "Sales",
                "workspaceName": "Finance",
                "owner": "Ada Lovelace",
                "endorsement": "Certified",
                "connectionMode": "Supported"
              },
              {
                "id": "8f3c1d2e-0000-4000-8000-000000000002",
                "name": "Personal",
                "endorsement": "None",
                "connectionMode": "Supported"
              },
              {
                "id": "8f3c1d2e-0000-4000-8000-000000000003",
                "name": "Live",
                "workspaceName": "Finance",
                "endorsement": "Promoted",
                "connectionMode": "Supported"
              },
              {
                "id": "8f3c1d2e-0000-4000-8000-000000000004",
                "name": "Azure",
                "workspaceName": "Finance",
                "endorsement": "None",
                "connectionMode": "UnsupportedAzureAnalysisServices"
              }
            ]
            """;
        await response.AssertOkJsonAsync(expected);
    }

    [Fact]
    public async Task ListSemanticModels_NotSignedIn_Returns409WithoutCallingService()
    {
        await using var api = await TestApi.StartAsync();

        using var response = await api.Client.GetAsync(Route, TestContext.Current.CancellationToken);

        Assert.Equal(HttpStatusCode.Conflict, response.StatusCode);
        Assert.Equal(nameof(ErrorCode.SignInRequired), await response.ReadProblemCodeAsync());
        Assert.Empty(api.SemanticModelSource.ReceivedCalls());
    }

    [Fact]
    public async Task ListSemanticModels_UnexpectedServiceResponse_Returns409WithErrorCode()
    {
        await using var api = await TestApi.StartAsync();
        var failure = new BravoException(ErrorCode.ServiceRequestFailed, "The Power BI service returned status 500.");
        await TestServiceAccount.SignInAsync(api);
        api.SemanticModelSource.ListAsync(Arg.Any<ServiceSession>(), Arg.Any<CancellationToken>()).ThrowsAsync(failure);

        using var response = await api.Client.GetAsync(Route, TestContext.Current.CancellationToken);

        Assert.Equal(HttpStatusCode.Conflict, response.StatusCode);
        Assert.Equal(nameof(ErrorCode.ServiceRequestFailed), await response.ReadProblemCodeAsync());
    }

    // The route never serves a cached list, so a model published after the first request appears in the second
    // response.
    [Fact]
    public async Task ListSemanticModels_CalledTwice_QueriesServiceEachTime()
    {
        await using var api = await TestApi.StartAsync();
        await TestServiceAccount.SignInAsync(api);
        SetUpModels(api, []);

        using var firstResponse = await api.Client.GetAsync(Route, TestContext.Current.CancellationToken);
        using var secondResponse = await api.Client.GetAsync(Route, TestContext.Current.CancellationToken);

        await api.SemanticModelSource.Received(2).ListAsync(Arg.Any<ServiceSession>(), Arg.Any<CancellationToken>());
    }

    private static void SetUpModels(TestApi api, SemanticModel[] models)
    {
        api.SemanticModelSource.ListAsync(Arg.Any<ServiceSession>(), Arg.Any<CancellationToken>())
            .Returns(Task.FromResult<IReadOnlyList<SemanticModel>>(models));
    }
}
