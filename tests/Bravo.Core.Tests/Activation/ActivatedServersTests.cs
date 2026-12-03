using Bravo.Core.Activation;
using Xunit;

namespace Bravo.Core.Tests.Activation;

public sealed class ActivatedServersTests
{
    private readonly ActivatedServers _servers = new();

    [Fact]
    public void Contains_ServerAndDatabaseOfARequest_AreFoundWhateverTheirCase()
    {
        _servers.Add(new ActivationRequest { ServerName = "Server01\\Tabular", DatabaseName = "Sales" });

        Assert.True(_servers.Contains("server01\\tabular", "SALES"));
    }

    [Fact]
    public void Contains_DatabaseThatNoRequestNamedForTheServer_IsNotFound()
    {
        _servers.Add(new ActivationRequest { ServerName = "server01", DatabaseName = "Sales" });
        _servers.Add(new ActivationRequest { ServerName = "server02", DatabaseName = "Budget" });

        Assert.False(_servers.Contains("server01", "Budget"));
    }

    [Fact]
    public void Contains_SecondDatabaseOfTheSameServer_IsFoundWithTheFirst()
    {
        _servers.Add(new ActivationRequest { ServerName = "server01", DatabaseName = "Sales" });
        _servers.Add(new ActivationRequest { ServerName = "server01", DatabaseName = "Budget" });

        Assert.True(_servers.Contains("server01", "Sales"));
        Assert.True(_servers.Contains("server01", "Budget"));
    }

    [Fact]
    public void Add_RequestWithoutADatabase_RecordsNothing()
    {
        _servers.Add(new ActivationRequest { ServerName = "server01" });
        _servers.Add(ActivationRequest.Empty);

        Assert.False(_servers.Contains("server01", ""));
    }

    // The web UI opens no report for such a request.
    [Fact]
    public void Add_RequestWhoseCommandLineHadErrors_RecordsNothing()
    {
        var request = new ActivationRequest
        {
            ServerName = "server01",
            DatabaseName = "Sales",
            CommandLineErrors = ["Unrecognized command or argument '--unknown'."],
        };

        _servers.Add(request);

        Assert.False(_servers.Contains("server01", "Sales"));
    }
}
