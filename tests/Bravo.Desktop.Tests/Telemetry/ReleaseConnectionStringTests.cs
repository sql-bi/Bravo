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
/// Verifies the connection string that the application project gives a release build, by reading the project
/// file. The tests run a development build, which doesn't contain it.
/// </summary>
/// <remarks>
/// No assertion message contains the connection string, so a failing test doesn't write it to the test output.
/// </remarks>
public sealed class ReleaseConnectionStringTests
{
    private static readonly XDocument s_project = XDocument.Load(
        Path.Combine(RepositoryRoot.Path, "src", "Bravo.Desktop", "Bravo.Desktop.csproj"));

    private static string ConnectionString =>
        s_project.Descendants(TelemetryServiceCollectionExtensions.ConnectionStringMetadataName).Single().Value;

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
        var metadata = s_project.Descendants("AssemblyMetadata").Single(item =>
            (string?)item.Attribute("Include") == TelemetryServiceCollectionExtensions.ConnectionStringMetadataName);

        Assert.Equal("'$(BravoReleaseBuild)' == 'true'", (string?)metadata.Attribute("Condition"));
    }
}
