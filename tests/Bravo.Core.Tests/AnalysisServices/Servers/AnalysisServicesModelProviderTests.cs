using System.Threading;
using System.Threading.Tasks;
using Bravo.Core.AnalysisServices.Servers;
using Bravo.Tests.Shared;
using Xunit;

namespace Bravo.Core.Tests.AnalysisServices.Servers;

public sealed class AnalysisServicesModelProviderTests
{
    private readonly FakeAnalysisServicesEngineClient _engineClient = new();
    private readonly AnalysisServicesModelProvider _provider;

    public AnalysisServicesModelProviderTests()
    {
        _provider = new AnalysisServicesModelProvider(_engineClient);
    }

    private static CancellationToken CancellationToken => TestContext.Current.CancellationToken;

    [Fact]
    public async Task Add_ReplacesModelWithSameId()
    {
        var model = new AnalysisServicesModel("1", "Sales 2026", "Data Source=new");
        _provider.Add(new AnalysisServicesModel("1", "Sales", "Data Source=old"));
        _provider.Add(model);

        await _provider.GetContentAsync("1", CancellationToken);

        Assert.Same(model, Assert.Single(_engineClient.Models));
        Assert.Equal("Sales 2026", (await _provider.GetFileNameAsync("1", CancellationToken)).Value);
    }

    [Fact]
    public async Task GetFileName_ReturnsValidName()
    {
        _provider.Add(new AnalysisServicesModel("1", "Sales: Q1/Q2", "Data Source=server"));

        var fileName = await _provider.GetFileNameAsync("1", CancellationToken);

        Assert.Equal("Sales_ Q1_Q2", fileName.Value);
    }
}
