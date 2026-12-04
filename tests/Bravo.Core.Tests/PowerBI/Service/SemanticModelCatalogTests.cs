using System;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;
using Bravo.Core.Errors;
using Bravo.Core.PowerBI.Service;
using NSubstitute;
using Xunit;

namespace Bravo.Core.Tests.PowerBI.Service;

public sealed class SemanticModelCatalogTests
{
    private static readonly SemanticModel s_sales = CreateModel("11111111-aaaa-bbbb-cccc-000000000001", "Sales");
    private static readonly SemanticModel s_budget = CreateModel("11111111-aaaa-bbbb-cccc-000000000002", "Budget");

    private readonly SignInScenario _scenario = new();
    private readonly ISemanticModelSource _source = Substitute.For<ISemanticModelSource>();
    private readonly SemanticModelCatalog _catalog;

    public SemanticModelCatalogTests()
    {
        _catalog = new SemanticModelCatalog(_source);
    }

    [Fact]
    public async Task ListAsync_ServiceReturnsModels_ReturnsThemUnchanged()
    {
        var session = _scenario.SetUpExistingSession();
        SetUpModels(session, s_sales, s_budget);

        var models = await _catalog.ListAsync(session, TestContext.Current.CancellationToken);

        Assert.Equal([s_sales, s_budget], models);
    }

    // An operation on an open model must not fetch the full model list from the service first.
    [Fact]
    public async Task GetAsync_ModelInCachedList_ReturnsItWithoutCallingService()
    {
        var session = _scenario.SetUpExistingSession();
        SetUpModels(session, s_sales, s_budget);
        await _catalog.ListAsync(session, TestContext.Current.CancellationToken);
        _source.ClearReceivedCalls();

        var model = await _catalog.GetAsync(session, s_budget.Id.ToUpperInvariant(), TestContext.Current.CancellationToken);

        Assert.Equal(s_budget, model);
        await _source.DidNotReceive().ListAsync(Arg.Any<ServiceSession>(), Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task GetAsync_ModelNotInCachedList_RefreshesListOnce()
    {
        var session = _scenario.SetUpExistingSession();
        SetUpModels(session, s_sales);
        await _catalog.ListAsync(session, TestContext.Current.CancellationToken);
        SetUpModels(session, s_sales, s_budget);

        var model = await _catalog.GetAsync(session, s_budget.Id, TestContext.Current.CancellationToken);

        Assert.Equal(s_budget, model);
    }

    [Fact]
    public async Task GetAsync_ModelNotListedByService_ThrowsSemanticModelNotFound()
    {
        var session = _scenario.SetUpExistingSession();
        SetUpModels(session, s_sales);

        var exception = await Assert.ThrowsAsync<BravoException>(
            () => _catalog.GetAsync(session, s_budget.Id, TestContext.Current.CancellationToken));

        Assert.Equal(ErrorCode.SemanticModelNotFound, exception.Code);
        Assert.DoesNotContain(s_budget.Id, exception.Message, StringComparison.Ordinal);
        await _source.Received(1).ListAsync(session, Arg.Any<CancellationToken>());
    }

    // Each session caches the model list of its own account. Another session must never find a model there.
    [Fact]
    public async Task GetAsync_ModelCachedByAnotherSession_ThrowsSemanticModelNotFound()
    {
        var firstSession = _scenario.SetUpExistingSession();
        var secondSession = _scenario.SetUpExistingSession();
        SetUpModels(firstSession, s_sales);
        SetUpModels(secondSession);
        await _catalog.ListAsync(firstSession, TestContext.Current.CancellationToken);

        var exception = await Assert.ThrowsAsync<BravoException>(
            () => _catalog.GetAsync(secondSession, s_sales.Id, TestContext.Current.CancellationToken));

        Assert.Equal(ErrorCode.SemanticModelNotFound, exception.Code);
    }

    private void SetUpModels(ServiceSession session, params SemanticModel[] models)
    {
        _source.ListAsync(session, Arg.Any<CancellationToken>())
            .Returns(Task.FromResult<IReadOnlyList<SemanticModel>>(models));
    }

    private static SemanticModel CreateModel(string id, string name)
    {
        return new SemanticModel
        {
            Id = id,
            Name = name,
            WorkspaceName = "Finance",
            Endorsement = SemanticModelEndorsement.None,
            Access = SemanticModelAccess.XmlaEndpoint,
        };
    }
}
