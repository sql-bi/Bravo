using System.IO;
using Bravo.Core.Startup;
using Bravo.Tests.Shared;
using Xunit;

namespace Bravo.Core.Tests.Startup;

/// <summary>
/// Verifies that the options support the same syntax as in Bravo 1.x.
/// </summary>
public sealed class CommandLineArgumentsTests
{
    [Fact]
    public void Parse_ReturnsNoneWithoutArguments()
    {
        Assert.Same(CommandLineArguments.None, CommandLineArguments.Parse([]));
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
        var arguments = CommandLineArguments.Parse(args);

        Assert.Equal("localhost:50000", arguments.Server);
        Assert.Equal("Sales", arguments.Database);
        Assert.Null(arguments.Error);
        Assert.Equal(args, arguments.Args);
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
    [InlineData(null, null, "--help")]
    public void Parse_ReturnsErrorForMissingValue(string? server, string? database, params string[] args)
    {
        var arguments = CommandLineArguments.Parse(args);

        Assert.Equal(server, arguments.Server);
        Assert.Equal(database, arguments.Database);
        Assert.Equal("startup/invalid-arguments", arguments.Error?.Code);
        Assert.Equal(args, arguments.Args);
    }

    [Fact]
    public void Parse_DoesNotReadArgumentsFromFile()
    {
        using var folder = new TemporaryFolder();
        var path = Path.Combine(folder.Path, "arguments.rsp");
        File.WriteAllText(path, "--server=localhost:50000 --database=Sales");

        var arguments = CommandLineArguments.Parse([$"@{path}"]);

        Assert.Null(arguments.Server);
        Assert.Null(arguments.Database);
        Assert.Contains($"@{path}", arguments.Error?.Detail);
    }

    [Fact]
    public void Parse_ExplainsEveryMistake()
    {
        var detail = CommandLineArguments.Parse(["--other"]).Error?.Detail;

        Assert.Contains("--other", detail);
        Assert.Contains("--server", detail);
        Assert.Contains("--database", detail);
    }
}
