using System.Data.Common;
using Bravo.Core.AnalysisServices.Servers;
using Xunit;

namespace Bravo.Core.Tests.AnalysisServices.Servers;

public sealed class AnalysisServicesModelTests
{
    private const string ApplicationName = "Bravo-1";

    [Theory]
    [InlineData(@"SERVER\TABULAR", "Sales", true)]
    [InlineData(@"server\tabular", "SALES", true)]
    [InlineData(@"server\tabular", "Budget", false)]
    [InlineData("server", "Sales", false)]
    public void Create_GivesSameIdToSameDatabase(string server, string database, bool isSame)
    {
        var model = AnalysisServicesModel.Create(@"server\tabular", "Sales", "Report");

        var otherModel = AnalysisServicesModel.Create(server, database, "Other report");

        Assert.Equal(isSame, otherModel.Id == model.Id);
    }

    [Theory]
    [InlineData("Report", "Report")]
    [InlineData(null, "Sales")]
    public void Create_UsesNameOfReportOrDatabase(string? reportName, string name)
    {
        Assert.Equal(name, AnalysisServicesModel.Create("server", "Sales", reportName).Name);
    }

    [Fact]
    public void Create_EscapesServerAndDatabase()
    {
        const string Server = "server;User ID=someone;Password=secret";
        const string Database = "Sales;Roles=Admin";

        var model = AnalysisServicesModel.Create(Server, Database, reportName: null);

        // These names are untrusted input.
        var values = new DbConnectionStringBuilder
        {
            ConnectionString = model.CreateConnectionString(ApplicationName),
        };
        Assert.Equal(3, values.Count);
        Assert.Equal(Server, values["Data Source"]);
        Assert.Equal(Database, values["Initial Catalog"]);
        Assert.Equal(ApplicationName, values["Application Name"]);
    }

    [Theory]
    [InlineData("Data Source=server;Initial Catalog=Sales;Cube=Model")]
    [InlineData("Data Source=server;Initial Catalog=Sales;Application Name=Other;")]
    public void CreateConnectionString_KeepsConnectionStringOfService(string connectionString)
    {
        var model = new AnalysisServicesModel("1", "Sales", connectionString);

        Assert.Equal($"{connectionString};Application Name=Bravo-1", model.CreateConnectionString(ApplicationName));
    }
}
