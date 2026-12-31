using System.Data.Common;
using System.Threading;
using System.Threading.Tasks;
using Bravo.Core.AnalysisServices;
using Bravo.Tests.Shared;
using Xunit;

namespace Bravo.Core.Tests.AnalysisServices;

public sealed class AnalysisServicesModelProviderTests
{
    private readonly FakeAnalysisServicesEngineClient _engineClient = new();
    private readonly AnalysisServicesModelProvider _provider;
    private readonly ApplicationSession _session = new();

    public AnalysisServicesModelProviderTests()
    {
        _provider = new AnalysisServicesModelProvider(_engineClient, _session);
    }

    private static CancellationToken CancellationToken => TestContext.Current.CancellationToken;

    [Theory]
    [InlineData(@"SERVER\TABULAR", "Sales", true)]
    [InlineData(@"server\tabular", "SALES", true)]
    [InlineData(@"server\tabular", "Budget", false)]
    [InlineData("server", "Sales", false)]
    public void AddModel_GivesSameIdToSameDatabase(string server, string database, bool isSame)
    {
        var model = _provider.AddModel(@"server\tabular", "Sales", "Report");

        var otherModel = _provider.AddModel(server, database, "Other report");

        Assert.Equal(isSame, otherModel.Id == model.Id);
    }

    [Theory]
    [InlineData("Report", "Report")]
    [InlineData(null, "Sales")]
    public void AddModel_TakesNameOfReportOrDatabase(string? reportName, string name)
    {
        Assert.Equal(name, _provider.AddModel("server", "Sales", reportName).Name);
    }

    [Fact]
    public void AddModel_NeverReadsServerAsOtherSettings()
    {
        const string Server = "server;User ID=someone;Password=secret";
        const string Database = "Sales;Roles=Admin";

        var model = _provider.AddModel(Server, Database, reportName: null);

        // These names are untrusted input.
        var values = new DbConnectionStringBuilder
        {
            ConnectionString = model.ConnectionString,
        };
        Assert.Equal(3, values.Count);
        Assert.Equal(Server, values["Data Source"]);
        Assert.Equal(Database, values["Initial Catalog"]);
        Assert.Equal(_session.ApplicationName, values["Application Name"]);
    }

    [Theory]
    [InlineData("Data Source=server;Initial Catalog=Sales;Cube=Model")]
    [InlineData("Data Source=server;Initial Catalog=Sales;Application Name=Other;")]
    public void AddSemanticModel_KeepsConnectionStringOfService(string connectionString)
    {
        var model = _provider.AddSemanticModel("1", "Sales", connectionString);

        Assert.Equal($"{connectionString};Application Name={_session.ApplicationName}", model.ConnectionString);
    }

    [Fact]
    public async Task AddSemanticModel_ReplacesServerAndName()
    {
        _provider.AddSemanticModel("1", "Sales", "Data Source=old");
        _provider.AddSemanticModel("1", "Sales 2026", "Data Source=new");

        await _provider.GetContentAsync("1", CancellationToken);

        var model = Assert.Single(_engineClient.Models);
        Assert.StartsWith("Data Source=new;", model.ConnectionString);
        Assert.Equal("Sales 2026", (await _provider.GetFileNameAsync("1", CancellationToken)).Value);
    }

    [Fact]
    public async Task GetFileName_ReturnsValidName()
    {
        var model = _provider.AddModel("server", "Sales", "Sales: Q1/Q2");

        var fileName = await _provider.GetFileNameAsync(model.Id, CancellationToken);

        Assert.Equal("Sales_ Q1_Q2", fileName.Value);
    }
}
