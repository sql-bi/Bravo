using Bravo.Platform.Windows.PowerBI.Service;
using Xunit;

namespace Bravo.Platform.Windows.Tests.PowerBI.Service;

public sealed class OnPremisesConnectionStringTests
{
    [Fact]
    public void Parse_ServiceConnectionString_ReturnsOnlyServerAndDatabase()
    {
        var parsed = OnPremisesConnectionString.Parse(
            "Provider=MSOLAP;Data Source=ssas.bravo.test\\tabular;Initial Catalog=Sales;User ID=svc;Password=secret");

        Assert.Equal(new OnPremisesConnectionString("ssas.bravo.test\\tabular", "Sales"), parsed);
        Assert.False(parsed.IsAzureAnalysisServices);
    }

    // A quoted value is a single value: the text after the semicolon inside it is not a separate property.
    [Fact]
    public void Parse_QuotedValueContainingSeparator_KeepsValueIntact()
    {
        var parsed = OnPremisesConnectionString.Parse("Data Source=\"ssas.bravo.test;Initial Catalog=Other\";Initial Catalog=Sales");

        Assert.Equal("ssas.bravo.test;Initial Catalog=Other", parsed.ServerName);
        Assert.Equal("Sales", parsed.DatabaseName);
    }

    [Theory]
    [InlineData("")]
    [InlineData("not a connection string")]
    [InlineData("Initial Catalog")]
    public void Parse_TextWithoutServerAndDatabase_ReturnsNullForBoth(string text)
    {
        var parsed = OnPremisesConnectionString.Parse(text);

        Assert.Null(parsed.ServerName);
        Assert.Null(parsed.DatabaseName);
    }

    [Theory]
    [InlineData("asazure://westeurope.asazure.windows.net/sales", true)]
    [InlineData("ASAZURE://westeurope.asazure.windows.net/sales", true)]
    [InlineData("link://sales.bravo.test/", true)]
    [InlineData("ssas.bravo.test", false)]
    [InlineData("https://ssas.bravo.test/olap/msmdpump.dll", false)]
    public void IsAzureAnalysisServices_ServerScheme_IdentifiesAzureAnalysisServices(string serverName, bool expected)
    {
        var parsed = OnPremisesConnectionString.Parse($"Data Source={serverName};Initial Catalog=Sales");

        Assert.Equal(expected, parsed.IsAzureAnalysisServices);
    }
}
