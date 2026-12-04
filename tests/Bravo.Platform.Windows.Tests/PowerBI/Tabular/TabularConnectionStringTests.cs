using System;
using System.Data.Common;
using Bravo.Platform.Windows.PowerBI.Tabular;
using Bravo.Platform.Windows.Tests.PowerBI.Service;
using Xunit;

namespace Bravo.Platform.Windows.Tests.PowerBI.Tabular;

public sealed class TabularConnectionStringTests
{
    [Fact]
    public void Create_Server_ConnectsWithTheWindowsIdentityAndATimeout()
    {
        var connectionString = TabularConnectionString.Create("localhost:51000", TimeSpan.FromSeconds(15));

        Assert.Equal(
            "Data Source=localhost:51000;Integrated Security=SSPI;Connect Timeout=15;Application Name=Bravo",
            connectionString);
    }

    // The server of an activation comes from a command line.
    [Fact]
    public void Create_ServerWithTheSeparatorOfAProperty_StaysOneValueAndAddsNoProperty()
    {
        var connectionString = TabularConnectionString.Create("server01;Password=secret;Initial Catalog=other", TimeSpan.FromSeconds(15));

        var properties = new DbConnectionStringBuilder { ConnectionString = connectionString };
        Assert.Equal("server01;Password=secret;Initial Catalog=other", properties["Data Source"]);
        Assert.False(properties.ContainsKey("Password"));
        Assert.False(properties.ContainsKey("Initial Catalog"));
    }

    [Fact]
    public void Create_WindowsIdentityConnection_ReturnsIntegratedSecurityConnectionString()
    {
        var connection = new TabularConnection
        {
            DataSource = "ssas.bravo.test",
            DatabaseName = "Sales",
            ConnectTimeout = TimeSpan.FromSeconds(15),
        };

        Assert.Equal(
            "Data Source=ssas.bravo.test;Integrated Security=SSPI;Connect Timeout=15;Application Name=Bravo",
            TabularConnectionString.Create(connection));
    }

    // The access token is set on the connection object, so the connection string of a connection that uses one
    // contains no secret and no Windows identity.
    [Fact]
    public void Create_AccessTokenConnection_OmitsIdentityAndSecrets()
    {
        var connection = new TabularConnection
        {
            DataSource = "powerbi://cluster.bravo.test/v1.0/myorg/Finance",
            DatabaseId = "11111111-aaaa-bbbb-cccc-000000000001",
            DatabaseName = "Sales; Password=secret",
            Credential = new FakeServiceCredential(),
            ConnectTimeout = TimeSpan.FromSeconds(60),
        };

        var connectionString = TabularConnectionString.Create(connection);

        var properties = new DbConnectionStringBuilder { ConnectionString = connectionString };
        Assert.Equal("powerbi://cluster.bravo.test/v1.0/myorg/Finance", properties["Data Source"]);
        Assert.Equal("Sales; Password=secret", properties["Initial Catalog"]);
        Assert.Equal("60", properties["Connect Timeout"]);
        Assert.Equal("Bravo", properties["Application Name"]);
        Assert.Equal(4, properties.Count);
        Assert.DoesNotContain(FakeServiceCredential.AccessToken, connectionString, StringComparison.Ordinal);
    }
}
