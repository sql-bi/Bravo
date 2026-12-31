using System;
using System.Data.Common;
using Bravo.Core.PowerBI.Service;
using Bravo.Tests.Shared;
using Microsoft.AnalysisServices.AdomdClient;
using Xunit;

namespace Bravo.Core.Tests.PowerBI.Service;

public sealed class ServiceSemanticModelDetailsTests
{
    private const string ApplicationName = "Bravo-1";

    private static readonly ServiceSemanticModelDetails s_model = new(
        "1",
        "Sales",
        "Finance",
        ServiceMetadataAccess.Granted,
        IsReadOnly: false,
        new Uri("https://api.example.invalid"));

    [Fact]
    public void CreateLiveConnectionString_FindsSemanticModelById()
    {
        var token = new ServiceToken(
            "token",
            DateTimeOffset.MaxValue,
            "user@contoso.com",
            FakeServiceAuthenticator.TenantId,
            FakeServiceHandler.CreateCloud("GlobalCloud"));

        var values = Parse(s_model.CreateLiveConnectionString(ApplicationName, token));

        Assert.Equal("pbiazure://api.example.invalid/", values["Data Source"]);
        Assert.Equal("sobe_wowvirtualserver-1", values["Initial Catalog"]);
        Assert.Equal("ClaimsToken", values["Integrated Security"]);
        Assert.Equal("token", values["Password"]);
        Assert.Equal(ApplicationName, values["Application Name"]);
    }

    [Theory]
    [InlineData("Finance", "Finance")]
    [InlineData("R&D 50% / \"EU\"; Data Source=other", "R%26D%2050%25%20%2F%20%22EU%22%3B%20Data%20Source%3Dother")]
    public void CreateWorkspaceConnectionString_EscapesWorkspaceName(string workspaceName, string escapedName)
    {
        var model = s_model with { WorkspaceName = workspaceName };

        var values = Parse(model.CreateWorkspaceConnectionString(ApplicationName));

        Assert.Equal($"powerbi://api.example.invalid/v1.0/myorg/{escapedName}", values["Data Source"]);
        Assert.Equal(ApplicationName, values["Application Name"]);
        Assert.Equal(2, values.Count);
    }

    [Fact]
    public void CreateWorkspaceConnectionString_QuotesDatabaseName()
    {
        const string Name = "Sales; \"Budget\" 'EU';Password=x";
        var model = s_model with { Name = Name };

        var connectionString = model.CreateWorkspaceConnectionString(ApplicationName, model.UniqueName);

        var values = Parse(connectionString);
        Assert.Equal("powerbi://api.example.invalid/v1.0/myorg/Finance", values["Data Source"]);
        Assert.Equal($"{Name}-1", values["Initial Catalog"]);
        Assert.Equal(ApplicationName, values["Application Name"]);
        Assert.False(values.ContainsKey("Password"));
        // The library has its own parser.
        using var connection = new AdomdConnection(connectionString);
        Assert.Equal($"{Name}-1", connection.Database);
    }

    private static DbConnectionStringBuilder Parse(string connectionString)
    {
        return new DbConnectionStringBuilder
        {
            ConnectionString = connectionString,
        };
    }
}
