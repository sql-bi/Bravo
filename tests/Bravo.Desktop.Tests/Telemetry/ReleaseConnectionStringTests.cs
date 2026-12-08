using System;
using System.IO;
using System.Linq;
using System.Xml.Linq;
using Bravo.Core.Telemetry;
using Bravo.Desktop.Telemetry;
using Microsoft.ApplicationInsights.Extensibility;
using Xunit;

namespace Bravo.Desktop.Tests.Telemetry;

/// <summary>
/// Verifies the connection string that a release build of the application and of the installer's custom action
/// library gets, by reading <c>src/Telemetry.props</c> and the project files. The tests run a development build,
/// which doesn't contain it.
/// </summary>
/// <remarks>
/// No assertion message contains the connection string, so a failing test doesn't write it to the test output.
/// </remarks>
public sealed class ReleaseConnectionStringTests
{
    private static readonly XDocument s_telemetryProperties = XDocument.Load(
        Path.Combine(RepositoryRoot.Path, "src", "Telemetry.props"));

    private static string ConnectionString =>
        s_telemetryProperties.Descendants(TelemetryServiceCollectionExtensions.ConnectionStringMetadataName).Single().Value;

    // The Application Insights JavaScript SDK in the web UI appends its path to the ingestion endpoint as
    // written, so a trailing slash would give a path with two slashes. A connection string copied from the
    // Azure portal has the slashes.
    [Fact]
    public void ConnectionString_AnyEndpoint_DoesNotEndWithASlash()
    {
        var pairs = ConnectionString.Split(';');

        Assert.False(
            Array.Exists(pairs, pair => pair.Contains("Endpoint=", StringComparison.OrdinalIgnoreCase) && pair.EndsWith('/')),
            "An endpoint in the connection string of the releases ends with a slash. Remove it.");
    }

    // A connection string without an ingestion endpoint would send to the global endpoint, which Microsoft
    // has deprecated.
    [Fact]
    public void ConnectionString_IngestionEndpoint_IsARegionalEndpointOverHttps()
    {
        using var configuration = new TelemetryConfiguration { ConnectionString = ConnectionString };

        var endpoint = configuration.EndpointContainer.Ingestion;

        Assert.True(
            endpoint.Scheme == Uri.UriSchemeHttps
                && endpoint.Host.EndsWith(".in.applicationinsights.azure.com", StringComparison.Ordinal),
            "The connection string of the releases doesn't have a regional ingestion endpoint that uses HTTPS.");
        Assert.False(
            ConnectionString.Contains(TelemetryOptions.DevelopmentInstrumentationKey, StringComparison.Ordinal),
            "The connection string of the releases has the instrumentation key of a development build.");
    }

    // Only a build with BravoReleaseBuild set to true gets the connection string in its assembly metadata.
    [Fact]
    public void ConnectionString_AssemblyMetadata_IsWrittenForAReleaseBuildOnly()
    {
        var metadata = s_telemetryProperties.Descendants("AssemblyMetadata").Single();

        Assert.Equal(TelemetryServiceCollectionExtensions.ConnectionStringMetadataName, (string?)metadata.Attribute("Include"));
        Assert.Equal("'$(BravoReleaseBuild)' == 'true'", (string?)metadata.Attribute("Condition"));
    }

    [Theory]
    [InlineData("Bravo.Desktop")]
    [InlineData("Bravo.Setup")]
    public void ConnectionString_ProjectThatSendsTelemetry_ImportsTheSharedFile(string projectName)
    {
        var project = XDocument.Load(Path.Combine(RepositoryRoot.Path, "src", projectName, projectName + ".csproj"));

        Assert.Contains(project.Descendants("Import"), import => (string?)import.Attribute("Project") == @"..\Telemetry.props");
    }

    // A copy anywhere else, such as a constant in a source file, would end up in a development build. The
    // assertion lists only file names.
    [Fact]
    public void ConnectionString_AnyOtherFileInSrc_DoesNotContainTheInstrumentationKey()
    {
        const string KeyName = "InstrumentationKey=";
        var instrumentationKey = ConnectionString.Split(';')
            .Single(pair => pair.StartsWith(KeyName, StringComparison.OrdinalIgnoreCase))[KeyName.Length..];
        var sourceDirectory = Path.Combine(RepositoryRoot.Path, "src");
        var telemetryPropertiesPath = Path.Combine(sourceDirectory, "Telemetry.props");

        var copies = Directory.EnumerateFiles(sourceDirectory, "*", SearchOption.AllDirectories)
            .Select(path => Path.GetRelativePath(sourceDirectory, path))
            .Where(path => !IsBuildOutput(path) && Path.Combine(sourceDirectory, path) != telemetryPropertiesPath)
            .Where(path => File.ReadAllText(Path.Combine(sourceDirectory, path)).Contains(instrumentationKey, StringComparison.OrdinalIgnoreCase));

        Assert.Empty(copies);
    }

    // The bin and obj directories that a build without the artifacts layout leaves in a project directory.
    private static bool IsBuildOutput(string relativePath)
    {
        return relativePath.Split(Path.DirectorySeparatorChar).Any(name => name is "bin" or "obj");
    }
}
