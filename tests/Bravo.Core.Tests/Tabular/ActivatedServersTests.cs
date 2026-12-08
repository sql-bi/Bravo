using Bravo.Core.Activation;
using Bravo.Core.Tabular;
using Xunit;

namespace Bravo.Core.Tests.Tabular;

public sealed class ActivatedServersTests
{
    private readonly ActivatedServers _servers = new();

    [Fact]
    public void Contains_ServerAndDatabaseOfAnActivation_AreFoundRegardlessOfCase()
    {
        _servers.Add(new AppActivationArguments { ServerName = "Server01\\Tabular", DatabaseName = "Sales" });

        Assert.True(_servers.Contains("server01\\tabular", "SALES"));
    }

    [Fact]
    public void Contains_DatabaseThatNoActivationSpecifiedForTheServer_IsNotFound()
    {
        _servers.Add(new AppActivationArguments { ServerName = "server01", DatabaseName = "Sales" });
        _servers.Add(new AppActivationArguments { ServerName = "server02", DatabaseName = "Budget" });

        Assert.False(_servers.Contains("server01", "Budget"));
    }

    [Fact]
    public void Contains_SecondDatabaseOfTheSameServer_IsFoundWithTheFirst()
    {
        _servers.Add(new AppActivationArguments { ServerName = "server01", DatabaseName = "Sales" });
        _servers.Add(new AppActivationArguments { ServerName = "server01", DatabaseName = "Budget" });

        Assert.True(_servers.Contains("server01", "Sales"));
        Assert.True(_servers.Contains("server01", "Budget"));
    }

    [Fact]
    public void Add_ActivationWithoutAServerOrADatabase_AddsNothing()
    {
        _servers.Add(new AppActivationArguments { ServerName = "server01" });
        _servers.Add(new AppActivationArguments { ServerName = "server01", DatabaseName = string.Empty });
        _servers.Add(new AppActivationArguments { ServerName = string.Empty, DatabaseName = "Sales" });
        _servers.Add(AppActivationArguments.Empty);

        Assert.False(_servers.Contains("server01", string.Empty));
        Assert.False(_servers.Contains(string.Empty, "Sales"));
    }

    // The web UI opens no model for such an activation.
    [Fact]
    public void Add_ActivationWhoseCommandLineHasErrors_AddsNothing()
    {
        var arguments = new AppActivationArguments
        {
            ServerName = "server01",
            DatabaseName = "Sales",
            CommandLineErrors = ["Unrecognized command or argument '--unknown'."],
        };

        _servers.Add(arguments);

        Assert.False(_servers.Contains("server01", "Sales"));
    }
}
