using System;
using Bravo.Core.Errors;
using Bravo.Core.PowerBI.Service;
using Bravo.Platform.Windows.PowerBI.Tabular;
using Bravo.Platform.Windows.Tests.PowerBI.Service;
using Xunit;

namespace Bravo.Platform.Windows.Tests.PowerBI.Tabular;

public sealed class SemanticModelConnectionTests
{
    private const string ModelId = "11111111-aaaa-bbbb-cccc-000000000001";

    private readonly FakeServiceCredential _credential = new();

    [Fact]
    public void Create_XmlaEndpointModel_ConnectsToWorkspaceOnSessionClusterWithSessionCredential()
    {
        var session = _credential.CreateSession();
        var model = CreateModel(SemanticModelAccess.XmlaEndpoint) with { WorkspaceName = "Finance & Co/2026" };

        var connection = SemanticModelConnection.Create(model, session);

        Assert.Equal("powerbi://cluster.bravo.test/v1.0/myorg/Finance%20%26%20Co%2F2026", connection.DataSource);
        Assert.Equal(ModelId, connection.DatabaseId);
        Assert.Equal("Sales", connection.DatabaseName);
        Assert.Same(_credential, connection.Credential);
        Assert.Equal(TimeSpan.FromSeconds(60), connection.ConnectTimeout);
    }

    [Fact]
    public void Create_LiveConnectionToOnPremisesServer_ConnectsToThatServerWithWindowsIdentity()
    {
        var model = CreateModel(SemanticModelAccess.OnPremisesAnalysisServices) with
        {
            OnPremisesServerName = "ssas.bravo.test\\tabular",
            OnPremisesDatabaseName = "Sales DW",
        };

        var connection = SemanticModelConnection.Create(model, _credential.CreateSession());

        Assert.Equal("ssas.bravo.test\\tabular", connection.DataSource);
        Assert.Equal("Sales DW", connection.DatabaseName);
        Assert.Null(connection.DatabaseId);
        Assert.Null(connection.Credential);
    }

    // With the Windows identity, the client library would sign in to a cloud service on its own, in a window of
    // its own.
    [Theory]
    [InlineData("powerbi://api.bravo.test/v1.0/myorg/Finance")]
    [InlineData("PBIAZURE://api.bravo.test")]
    [InlineData("pbidedicated://cluster.bravo.test")]
    [InlineData("asazure://westeurope.asazure.windows.net/sales")]
    [InlineData("link://sales.bravo.test/")]
    public void Create_LiveConnectionToCloudServiceServer_ThrowsConnectionNotSupported(string serverName)
    {
        var model = CreateModel(SemanticModelAccess.OnPremisesAnalysisServices) with
        {
            OnPremisesServerName = serverName,
            OnPremisesDatabaseName = "Sales",
        };

        AssertConnectionNotSupported(model);
    }

    [Theory]
    [InlineData(null, "Sales")]
    [InlineData("ssas.bravo.test", null)]
    [InlineData("", "Sales")]
    public void Create_LiveConnectionWithoutServerOrDatabase_ThrowsConnectionNotSupported(string? serverName, string? databaseName)
    {
        var model = CreateModel(SemanticModelAccess.OnPremisesAnalysisServices) with
        {
            OnPremisesServerName = serverName,
            OnPremisesDatabaseName = databaseName,
        };

        AssertConnectionNotSupported(model);
    }

    [Theory]
    [InlineData(SemanticModelAccess.AzureAnalysisServices)]
    [InlineData(SemanticModelAccess.ServiceOnly)]
    public void Create_AzureAnalysisServicesOrServiceOnlyModel_ThrowsConnectionNotSupported(SemanticModelAccess access)
    {
        AssertConnectionNotSupported(CreateModel(access));
    }

    [Fact]
    public void Create_XmlaEndpointModelWithoutWorkspaceName_ThrowsConnectionNotSupported()
    {
        AssertConnectionNotSupported(CreateModel(SemanticModelAccess.XmlaEndpoint) with { WorkspaceName = null });
    }

    private void AssertConnectionNotSupported(SemanticModel model)
    {
        var exception = Assert.Throws<BravoException>(() => SemanticModelConnection.Create(model, _credential.CreateSession()));

        Assert.Equal(ErrorCode.SemanticModelConnectionNotSupported, exception.Code);
    }

    private static SemanticModel CreateModel(SemanticModelAccess access)
    {
        return FakeSemanticModelSource.CreateModel(ModelId, access);
    }
}
