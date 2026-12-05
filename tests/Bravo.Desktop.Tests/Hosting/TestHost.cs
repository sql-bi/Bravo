using System;
using Bravo.Core.Hosting;
using Bravo.Core.Network;
using Bravo.Core.Telemetry;
using Bravo.Desktop.Hosting;
using Microsoft.ApplicationInsights.Extensibility;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using NSubstitute;

namespace Bravo.Desktop.Tests.Hosting;

/// <summary>
/// Creates the application the same way <c>Program.Main</c> does, as a development build that stores its data
/// in a directory owned by the test. The proxy credential store is a substitute, so that no test reads or
/// writes Windows Credential Manager on the machine it runs on. A telemetry connection string is accepted
/// only if its ingestion endpoint is a loopback address, so that no test sends telemetry off the machine.
/// </summary>
internal static class TestHost
{
    public const string Version = "1.1.0";

    public static BravoHostEnvironment CreateEnvironment(TemporaryDirectory appData, string? environmentName = null)
    {
        return new BravoHostEnvironment
        {
            EnvironmentName = environmentName ?? Environments.Development,
            ApplicationVersion = Version,
            ContentRootPath = AppContext.BaseDirectory,
            AppDataDirectory = appData.Path,
        };
    }

    public static BravoApplicationBuilder CreateBuilder(TemporaryDirectory appData, BravoApplicationOptions? options = null)
    {
        options ??= new BravoApplicationOptions { EnvironmentName = Environments.Development };

        return CreateBuilder(options, CreateEnvironment(appData));
    }

    /// <summary>
    /// Creates the builder of a release build. Don't build it in a test that runs on a developer machine. A
    /// release build writes its warnings to the Windows Event Log.
    /// </summary>
    public static BravoApplicationBuilder CreateReleaseBuilder(TemporaryDirectory appData)
    {
        var options = new BravoApplicationOptions { EnvironmentName = Environments.Production };

        return CreateBuilder(options, CreateEnvironment(appData, Environments.Production));
    }

    private static BravoApplicationBuilder CreateBuilder(BravoApplicationOptions options, BravoHostEnvironment environment)
    {
        var builder = BravoApplication.CreateBuilder(options, environment, TelemetrySession.Create());
        builder.Services.AddSingleton(Substitute.For<IProxyCredentialStore>());
        builder.Services.PostConfigure<TelemetryOptions>(ThrowIfNotLoopback);

        return builder;
    }

    private static void ThrowIfNotLoopback(TelemetryOptions options)
    {
        if (options.ConnectionString is null)
        {
            return;
        }

        // Ask the Application Insights SDK for the endpoint that it would send to. For a connection string
        // without an ingestion endpoint, that's the SDK's default endpoint.
        using var configuration = new TelemetryConfiguration { ConnectionString = options.ConnectionString };
        if (!configuration.EndpointContainer.Ingestion.IsLoopback)
        {
            throw new InvalidOperationException(
                "A test configured a telemetry connection string whose ingestion endpoint isn't a loopback address.");
        }
    }
}
