using System;
using System.Data.Common;
using Bravo.Platform.Windows.PowerBI.Tabular;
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
}
