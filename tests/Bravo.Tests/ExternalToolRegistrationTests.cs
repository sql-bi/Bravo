using System;
using System.IO;
using System.Text.Json.Nodes;
using Bravo.Core.Startup;
using Xunit;

namespace Bravo.Tests;

/// <summary>
/// Tests the file that registers Bravo as an external tool in Power BI Desktop. Deployment scripts and other installers
/// might depend on the file name, the tool name and the arguments, so these must never change.
/// </summary>
public sealed class ExternalToolRegistrationTests
{
    private readonly JsonNode _registration;

    public ExternalToolRegistrationTests()
    {
        // The build copies the file to the output folder. The installer installs it under the same name.
        var path = Path.Combine(AppContext.BaseDirectory, "bravo.pbitool.json");
        _registration = JsonNode.Parse(File.ReadAllText(path))!;
    }

    [Fact]
    public void Name_IsBravo()
    {
        Assert.Equal("Bravo", (string?)_registration["name"]);
    }

    [Fact]
    public void Path_IsPlaceholderOfInstaller()
    {
        Assert.Equal("{BravoPath}", (string?)_registration["path"]);
    }

    [Fact]
    public void Arguments_PassServerAndDatabaseThatBravoReads()
    {
        var arguments = (string?)_registration["arguments"];

        Assert.Equal("--server=\"%server%\" --database=\"%database%\"", arguments);
        // Windows splits the command line and removes the quotation marks before Bravo receives the arguments.
        var args = arguments!
            .Replace("%server%", "localhost:50000")
            .Replace("%database%", "Sales")
            .Replace("\"", "")
            .Split(' ');
        Assert.Equal(new StartupArguments("localhost:50000", "Sales", Error: null), CommandLineArguments.Parse(args));
    }

    [Fact]
    public void IconData_IsImageOfBravo()
    {
        using var stream = typeof(Program).Assembly.GetManifestResourceStream(typeof(Program), "Assets.bravo.png")!;
        var image = new byte[stream.Length];
        stream.ReadExactly(image);

        Assert.Equal($"image/png;base64,{Convert.ToBase64String(image)}", (string?)_registration["iconData"]);
    }
}
