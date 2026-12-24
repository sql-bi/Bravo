using Bravo.Core.Startup;
using Xunit;

namespace Bravo.Tests;

/// <summary>
/// Verifies that the options support the same syntax as in Bravo 1.x.
/// </summary>
public sealed class CommandLineArgumentsTests
{
    [Fact]
    public void Parse_ReturnsNoneWithoutArguments()
    {
        Assert.Same(StartupArguments.None, CommandLineArguments.Parse([]));
    }

    [Theory]
    [InlineData("--server=localhost:50000", "--database=Sales")]
    [InlineData("--server:localhost:50000", "--database:Sales")]
    [InlineData("--server", "localhost:50000", "--database", "Sales")]
    [InlineData("-s=localhost:50000", "-d=Sales")]
    [InlineData("-s:localhost:50000", "-d:Sales")]
    [InlineData("-s", "localhost:50000", "-d", "Sales")]
    [InlineData("-slocalhost:50000", "-dSales")]
    [InlineData("--database=Sales", "--server=localhost:50000")]
    public void Parse_ReturnsServerAndDatabase(params string[] args)
    {
        Assert.Equal(new StartupArguments("localhost:50000", "Sales", Error: null), CommandLineArguments.Parse(args));
    }

    [Fact]
    public void Parse_KeepsValidValuesAfterError()
    {
        var arguments = CommandLineArguments.Parse(["--server=localhost:50000", "--database=Sales", "--other"]);

        Assert.Equal("localhost:50000", arguments.Server);
        Assert.Equal("Sales", arguments.Database);
        Assert.Equal("startup/invalid-arguments", arguments.Error?.Code);
    }

    [Theory]
    [InlineData("localhost:50000", null, "--server=localhost:50000")]
    [InlineData(null, "Sales", "--database=Sales")]
    [InlineData(null, "Sales", "--server=", "--database=Sales")]
    [InlineData(null, "Sales", "--server", "--database=Sales")]
    [InlineData(null, "Sales", "--server=localhost:50000", "--server=localhost:50001", "--database=Sales")]
    [InlineData(null, null, @"C:\Reports\Sales.pbix")]
    [InlineData(null, null, "@missing.rsp")]
    [InlineData(null, null, "--help")]
    public void Parse_ReturnsErrorForMissingValue(string? server, string? database, params string[] args)
    {
        var arguments = CommandLineArguments.Parse(args);

        Assert.Equal(server, arguments.Server);
        Assert.Equal(database, arguments.Database);
        Assert.Equal("startup/invalid-arguments", arguments.Error?.Code);
    }

    [Fact]
    public void Parse_ExplainsEveryMistake()
    {
        var error = CommandLineArguments.Parse(["--other"]).Error;

        Assert.Contains("--other", error?.Exception?.Message);
        Assert.Contains("--server", error?.Exception?.Message);
        Assert.Contains("--database", error?.Exception?.Message);
    }
}
