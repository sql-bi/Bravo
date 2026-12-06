using System;
using System.IO;
using System.Reflection;
using System.Reflection.Emit;
using Bravo.Core.Activation;
using Bravo.Desktop.Development;
using Bravo.Desktop.Hosting;
using Microsoft.Extensions.Hosting;
using Xunit;

namespace Bravo.Desktop.Tests.Hosting;

public sealed class BravoApplicationOptionsTests
{
    [Fact]
    public void Parse_NoArguments_ReturnsTheEmptyActivationArguments()
    {
        var arguments = ParseActivation([]);

        Assert.Same(AppActivationArguments.Empty, arguments);
    }

    [Theory]
    [InlineData("--server", "--database")]
    [InlineData("-s", "-d")]
    public void Parse_ServerAndDatabase_ReturnsBothWithNoError(string serverOption, string databaseOption)
    {
        var arguments = ParseActivation([serverOption, "localhost:12345", databaseOption, "db"]);

        Assert.Equal(("localhost:12345", "db"), (arguments.ServerName, arguments.DatabaseName));
        Assert.Null(arguments.ParentProcessId);
        Assert.Empty(arguments.CommandLineErrors);
    }

    // These are the arguments from the Power BI Desktop external tool registration, as Windows splits them:
    // --server="%server%" --database="%database%".
    [Fact]
    public void Parse_ValuesAfterAnEqualsSign_ReturnsThem()
    {
        var arguments = ParseActivation(["--server=localhost:12345", "--database=db"]);

        Assert.Equal(("localhost:12345", "db"), (arguments.ServerName, arguments.DatabaseName));
        Assert.Empty(arguments.CommandLineErrors);
    }

    [Fact]
    public void Parse_ParentProcessId_ReturnsIt()
    {
        var arguments = ParseActivation(["--server", "localhost:12345", "--database", "db", "--ppid", "42"]);

        Assert.Equal(42, arguments.ParentProcessId);
        Assert.Empty(arguments.CommandLineErrors);
    }

    [Fact]
    public void Parse_ServerWithoutDatabase_KeepsTheServerAndReportsAnError()
    {
        var arguments = ParseActivation(["--server", "localhost:12345"]);

        Assert.Equal("localhost:12345", arguments.ServerName);
        Assert.Null(arguments.DatabaseName);
        Assert.NotEmpty(arguments.CommandLineErrors);
    }

    [Theory]
    [InlineData("--ppid", "abc")]
    [InlineData("--ppid", "")]
    [InlineData("--ppid")]
    public void Parse_ParentProcessIdThatIsNotANumber_ReportsAnErrorAndKeepsTheRest(params string[] parentProcessId)
    {
        string[] args = ["--server", "localhost:12345", "--database", "db", .. parentProcessId];

        var arguments = ParseActivation(args);

        Assert.Null(arguments.ParentProcessId);
        Assert.Equal(("localhost:12345", "db"), (arguments.ServerName, arguments.DatabaseName));
        Assert.NotEmpty(arguments.CommandLineErrors);
    }

    [Theory]
    [InlineData(@"C:\Reports\Contoso.pbix")]
    [InlineData("--help")]
    [InlineData("--version")]
    [InlineData("/server")]
    public void Parse_UnknownArgument_ReportsItAndReturnsNoValue(string argument)
    {
        var arguments = ParseActivation([argument]);

        Assert.Null(arguments.ServerName);
        Assert.Null(arguments.DatabaseName);
        Assert.Contains(arguments.CommandLineErrors, error => error.Contains(argument));
    }

    [Fact]
    public void Parse_ResponseFile_IsAnUnknownArgumentAndIsNotRead()
    {
        string[] args = ["@arguments.rsp", "--server", "localhost:12345", "--database", "db"];

        var arguments = ParseActivation(args);

        var error = Assert.Single(arguments.CommandLineErrors);
        Assert.Contains("@arguments.rsp", error);
    }

    [Fact]
    public void Parse_ReleaseBuild_HasNoDevelopmentOptions()
    {
        var options = BravoApplicationOptions.Parse(["--server", "localhost:12345", "--database", "db"], Environments.Production);

        Assert.Equal(Environments.Production, options.EnvironmentName);
        AssertNoDevelopmentOptions(options);
    }

    [Theory]
    [InlineData("--dev-origin=http://127.0.0.1:8098")]
    [InlineData("--dev-connection-file=host.json")]
    [InlineData("--dev-update-feed=http://127.0.0.1:8099/currentversion.json")]
    [InlineData(@"--dev-data-folder=C:\Tests\data")]
    [InlineData(@"--dev-policy-key=Software\Bravo.Tests\Policies")]
    [InlineData("--dev-telemetry-endpoint=http://127.0.0.1:8097")]
    [InlineData("--dev-crash=window")]
    [InlineData(@"--dev-browser-executable-folder=C:\Tests\runtime")]
    public void Parse_DevelopmentOptionInAReleaseBuild_IsAnUnknownArgument(string argument)
    {
        var options = BravoApplicationOptions.Parse([argument], Environments.Production);

        AssertNoDevelopmentOptions(options);
        Assert.Contains(options.ActivationArguments.CommandLineErrors, error => error.Contains(argument));
    }

    [Fact]
    public void Parse_DevelopmentBuildWithNoArguments_ReturnsTheEmptyActivationArgumentsAndNoDevelopmentOption()
    {
        var options = ParseDevelopment([]);

        Assert.Equal(Environments.Development, options.EnvironmentName);
        Assert.Same(AppActivationArguments.Empty, options.ActivationArguments);
        AssertNoDevelopmentOptions(options);
    }

    [Theory]
    [InlineData("--dev-origin=http://127.0.0.1:8098", "--dev-connection-file=host.json")]
    [InlineData("--dev-origin", "http://127.0.0.1:8098", "--dev-connection-file", "host.json")]
    public void Parse_DevelopmentOptionsInADevelopmentBuild_ReturnsThemWithNoError(params string[] args)
    {
        var options = ParseDevelopment(args);

        Assert.Equal("http://127.0.0.1:8098", options.AllowedOrigin);
        Assert.Equal(Path.GetFullPath("host.json"), options.ConnectionFilePath);
        Assert.Same(AppActivationArguments.Empty, options.ActivationArguments);
    }

    [Fact]
    public void Parse_DevelopmentOptionsAmongTheExternalToolArguments_ReturnsBoth()
    {
        string[] args = ["--server=localhost:12345", "--dev-origin=http://127.0.0.1:8098", "--database=db"];

        var options = ParseDevelopment(args);

        Assert.Equal("http://127.0.0.1:8098", options.AllowedOrigin);
        Assert.Equal(("localhost:12345", "db"), (options.ActivationArguments.ServerName, options.ActivationArguments.DatabaseName));
        Assert.Empty(options.ActivationArguments.CommandLineErrors);
    }

    [Theory]
    [InlineData("localhost:8098")]
    [InlineData("http://127.0.0.1:8098/")]
    [InlineData("http://127.0.0.1:8098/index.html")]
    [InlineData("file:///C:/index.html")]
    [InlineData("*")]
    public void Parse_DevelopmentOriginThatIsNotAnOrigin_AllowsNoOriginAndReportsAnError(string origin)
    {
        var options = ParseDevelopment(["--dev-origin", origin]);

        Assert.Null(options.AllowedOrigin);
        Assert.Contains(options.ActivationArguments.CommandLineErrors, error => error.Contains(origin));
    }

    [Fact]
    public void Parse_TelemetryEndpointInADevelopmentBuild_ReturnsItsOrigin()
    {
        var options = ParseDevelopment(["--dev-telemetry-endpoint=http://127.0.0.1:8097"]);

        Assert.Equal("http://127.0.0.1:8097", options.TelemetryEndpoint);
        Assert.Same(AppActivationArguments.Empty, options.ActivationArguments);
    }

    [Theory]
    [InlineData("http://127.0.0.1:8097/")]
    [InlineData("http://127.0.0.1:8097/v2/track")]
    [InlineData("127.0.0.1:8097")]
    public void Parse_TelemetryEndpointThatIsNotAnOrigin_ReturnsNoEndpointAndReportsAnError(string endpoint)
    {
        var options = ParseDevelopment(["--dev-telemetry-endpoint", endpoint]);

        Assert.Null(options.TelemetryEndpoint);
        Assert.Contains(options.ActivationArguments.CommandLineErrors, error => error.Contains(endpoint));
    }

    [Fact]
    public void Parse_UpdateFeedInADevelopmentBuild_ReturnsItsAddress()
    {
        var options = ParseDevelopment(["--dev-update-feed=http://127.0.0.1:8099/currentversion.json"]);

        Assert.Equal(new Uri("http://127.0.0.1:8099/currentversion.json"), options.UpdateFeedAddress);
        Assert.Same(AppActivationArguments.Empty, options.ActivationArguments);
    }

    [Theory]
    [InlineData("currentversion.json")]
    [InlineData("file:///C:/feed/currentversion.json")]
    [InlineData("ftp://127.0.0.1/currentversion.json")]
    public void Parse_UpdateFeedThatIsNotAWebAddress_ReturnsNoFeedAndReportsAnError(string address)
    {
        var options = ParseDevelopment(["--dev-update-feed", address]);

        Assert.Null(options.UpdateFeedAddress);
        Assert.Contains(options.ActivationArguments.CommandLineErrors, error => error.Contains(address));
    }

    [Fact]
    public void Parse_DataFolderInADevelopmentBuild_ReturnsItsFullPath()
    {
        var options = ParseDevelopment(["--dev-data-folder", "data"]);

        Assert.Equal(Path.GetFullPath("data"), options.AppDataDirectory);
        Assert.Same(AppActivationArguments.Empty, options.ActivationArguments);
    }

    [Fact]
    public void Parse_DataFolderThatIsNotAPath_ReturnsNoDirectoryAndReportsAnError()
    {
        var options = ParseDevelopment(["--dev-data-folder", "C:\\data\0"]);

        Assert.Null(options.AppDataDirectory);
        Assert.Contains(options.ActivationArguments.CommandLineErrors, error => error.Contains("--dev-data-folder"));
    }

    [Fact]
    public void Parse_BrowserExecutableFolderInADevelopmentBuild_ReturnsItsFullPath()
    {
        var options = ParseDevelopment(["--dev-browser-executable-folder", "runtime"]);

        Assert.Equal(Path.GetFullPath("runtime"), options.BrowserExecutableFolder);
        Assert.Same(AppActivationArguments.Empty, options.ActivationArguments);
    }

    [Fact]
    public void Parse_PolicyKeyInADevelopmentBuild_ReturnsItsName()
    {
        var options = ParseDevelopment([@"--dev-policy-key=Software\Bravo.Tests\Policies"]);

        Assert.Equal(@"Software\Bravo.Tests\Policies", options.PolicyKeyName);
        Assert.Same(AppActivationArguments.Empty, options.ActivationArguments);
    }

    [Theory]
    [InlineData(" ")]
    [InlineData(@"\Software\Bravo.Tests\Policies")]
    [InlineData(@"HKEY_CURRENT_USER\Software\Bravo.Tests\Policies")]
    [InlineData(@"HKCU\Software\Bravo.Tests\Policies")]
    [InlineData(@"HKLM\Software\Bravo.Tests\Policies")]
    [InlineData(@"hkcr\Bravo.Tests\Policies")]
    [InlineData(@"HKU\Bravo.Tests\Policies")]
    [InlineData(@"HKCC\Bravo.Tests\Policies")]
    public void Parse_PolicyKeyThatIsNotAKeyUnderCurrentUser_ReturnsNoKeyAndReportsAnError(string keyName)
    {
        var options = ParseDevelopment(["--dev-policy-key", keyName]);

        Assert.Null(options.PolicyKeyName);
        Assert.Contains(options.ActivationArguments.CommandLineErrors, error => error.Contains("--dev-policy-key"));
    }

    // The registry rejects a key name longer than 255 characters with an exception.
    [Fact]
    public void Parse_PolicyKeyWithANameThatIsTooLong_ReturnsNoKeyAndReportsAnError()
    {
        var keyName = $@"Software\Bravo.Tests\{new string('k', 256)}";

        var options = ParseDevelopment(["--dev-policy-key", keyName]);

        Assert.Null(options.PolicyKeyName);
        Assert.Contains(options.ActivationArguments.CommandLineErrors, error => error.Contains("--dev-policy-key"));
    }

    [Theory]
    [InlineData("--dev-crash=window", "Window")]
    [InlineData("--dev-crash=Unobserved", "Unobserved")]
    public void Parse_CrashInADevelopmentBuild_ReturnsWhereToCrash(string argument, string crash)
    {
        var options = ParseDevelopment([argument]);

        Assert.Equal(Enum.Parse<DevelopmentCrash>(crash), options.Crash);
        Assert.Same(AppActivationArguments.Empty, options.ActivationArguments);
    }

    [Fact]
    public void Parse_CrashAtAnUnknownPlace_ReturnsNoCrashAndReportsAnError()
    {
        var options = ParseDevelopment(["--dev-crash=everywhere"]);

        Assert.Null(options.Crash);
        Assert.Contains(options.ActivationArguments.CommandLineErrors, error => error.Contains("everywhere"));
    }

    [Fact]
    public void Parse_DevelopmentOptionWithoutAValue_ReportsAnErrorAndLeavesItUnset()
    {
        var options = ParseDevelopment(["--dev-connection-file"]);

        Assert.Null(options.ConnectionFilePath);
        Assert.NotEmpty(options.ActivationArguments.CommandLineErrors);
    }

    [Fact]
    public void GetEnvironmentName_AssemblyMarkedAsAReleaseBuild_IsProduction()
    {
        var assembly = DefineAssembly(releaseBuild: "true");

        Assert.Equal(Environments.Production, BravoApplicationOptions.GetEnvironmentName(assembly));
    }

    [Theory]
    [InlineData(null)]
    [InlineData("false")]
    [InlineData("")]
    public void GetEnvironmentName_AssemblyNotMarkedAsAReleaseBuild_IsDevelopment(string? releaseBuild)
    {
        var assembly = DefineAssembly(releaseBuild);

        Assert.Equal(Environments.Development, BravoApplicationOptions.GetEnvironmentName(assembly));
    }

    // Users and the external tool registration both start a release build.
    private static AppActivationArguments ParseActivation(string[] args)
    {
        return BravoApplicationOptions.Parse(args, Environments.Production).ActivationArguments;
    }

    private static BravoApplicationOptions ParseDevelopment(string[] args)
    {
        return BravoApplicationOptions.Parse(args, Environments.Development);
    }

    private static void AssertNoDevelopmentOptions(BravoApplicationOptions options)
    {
        Assert.Null(options.AppDataDirectory);
        Assert.Null(options.AllowedOrigin);
        Assert.Null(options.ConnectionFilePath);
        Assert.Null(options.UpdateFeedAddress);
        Assert.Null(options.PolicyKeyName);
        Assert.Null(options.TelemetryEndpoint);
        Assert.Null(options.Crash);
        Assert.Null(options.BrowserExecutableFolder);
    }

    private static AssemblyBuilder DefineAssembly(string? releaseBuild)
    {
        var assembly = AssemblyBuilder.DefineDynamicAssembly(new AssemblyName("Bravo.Tests.Options"), AssemblyBuilderAccess.Run);
        if (releaseBuild is not null)
        {
            var constructor = typeof(AssemblyMetadataAttribute).GetConstructor([typeof(string), typeof(string)])!;
            object[] arguments = [BravoApplicationOptions.ReleaseBuildMetadataName, releaseBuild];
            assembly.SetCustomAttribute(new CustomAttributeBuilder(constructor, arguments));
        }

        return assembly;
    }
}
