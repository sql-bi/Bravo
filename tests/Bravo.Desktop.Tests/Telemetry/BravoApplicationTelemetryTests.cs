using System;
using System.IO;
using System.Reflection;
using System.Reflection.Emit;
using System.Threading;
using System.Threading.Tasks;
using Bravo.Core.Policies;
using Bravo.Core.Telemetry;
using Bravo.Desktop.Hosting;
using Bravo.Desktop.Telemetry;
using Bravo.Desktop.Tests.Hosting;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Options;
using Xunit;

namespace Bravo.Desktop.Tests.Telemetry;

/// <summary>
/// Verifies how the application builder configures telemetry.
/// </summary>
public sealed class BravoApplicationTelemetryTests : IDisposable
{
    private readonly TemporaryDirectory _appData = new();

    public void Dispose()
    {
        _appData.Dispose();
    }

    [Fact]
    public void CreateBuilder_DevelopmentBuild_HasNoConnectionString()
    {
        var options = GetTelemetryOptions(TestHost.CreateBuilder(_appData));

        Assert.Null(options.ConnectionString);
    }

    [Fact]
    public void CreateBuilder_DevelopmentBuildWithATelemetryEndpoint_SendsOnlyToThatEndpoint()
    {
        var options = GetTelemetryOptions(TestHost.CreateBuilder(_appData, CreateOptions("http://127.0.0.1:8097")));

        Assert.Equal(
            "InstrumentationKey=00000000-0000-0000-0000-000000000000;IngestionEndpoint=http://127.0.0.1:8097",
            options.ConnectionString);
    }

    [Fact]
    public void CreateBuilder_AnyBuild_StoresUnsentTelemetryInTheDataDirectory()
    {
        var options = GetTelemetryOptions(TestHost.CreateBuilder(_appData));

        Assert.Equal(Path.Combine(_appData.Path, "Telemetry"), options.StorageDirectory);
    }

    // The telemetry client depends on the policies, and Run must be the first to read them. Otherwise a
    // policy key that can't be read would make Build throw.
    [Fact]
    public async Task Build_AnyBuild_DoesNotReadThePolicies()
    {
        var wasRead = false;
        var builder = TestHost.CreateBuilder(_appData);
        builder.Services.AddSingleton(_ =>
        {
            wasRead = true;
            return ApplicationPolicies.None;
        });

        await using var app = builder.Build();

        Assert.False(wasRead);
    }

    // The service is registered before every other hosted service, so it starts first. The telemetry client
    // must already send by then, wherever the builder adds telemetry.
    [Fact]
    public async Task Start_FirstHostedServiceTracksAnExceptionWhileItStarts_SendsTheException()
    {
        await using var ingestion = new TestIngestion();
        var builder = TestHost.CreateBuilder(_appData, CreateOptions(ingestion.Origin));
        builder.Services.AddSingleton(new ApplicationPolicies { TelemetryEnabled = true });
        builder.Services.Insert(0, ServiceDescriptor.Singleton<IHostedService>(services =>
            new TrackingService(services.GetRequiredService<ITelemetryClient>())));
        await using var app = builder.Build();

        await app.StartAsync(TestContext.Current.CancellationToken);

        var item = await ingestion.WaitForItemAsync();
        var exception = item.GetProperty("data").GetProperty("baseData").GetProperty("exceptions")[0];
        Assert.Equal(TrackingService.Message, exception.GetProperty("message").GetString());
    }

    [Fact]
    public async Task Start_TelemetryEndpoint_SendsATrackedExceptionToThatEndpoint()
    {
        await using var ingestion = new TestIngestion();
        var builder = TestHost.CreateBuilder(_appData, CreateOptions(ingestion.Origin));
        builder.Services.AddSingleton(new ApplicationPolicies { TelemetryEnabled = true });
        await using var app = builder.Build();
        await app.StartAsync(TestContext.Current.CancellationToken);

        app.Services.GetRequiredService<ITelemetryClient>().TrackException(new InvalidOperationException("Something failed."));

        var item = await ingestion.WaitForItemAsync();
        var session = app.Services.GetRequiredService<TelemetrySession>();
        Assert.Equal(session.Id, item.GetProperty("tags").GetProperty("ai.session.id").GetString());
        Assert.Equal("None", item.GetProperty("data").GetProperty("baseData").GetProperty("properties").GetProperty("PublishMode").GetString());
    }

    // The tests run a development build. It must not contain the connection string of the releases, so that no
    // test and no development build can send telemetry to the Application Insights resource of the releases.
    [Fact]
    public void GetConnectionString_DevelopmentBuild_ReturnsNull()
    {
        var connectionString = TelemetryServiceCollectionExtensions.GetConnectionString(typeof(BravoApplication).Assembly);

        // Assert.Null would print the start of the connection string.
        Assert.True(connectionString is null, "The development build contains the connection string of the releases.");
    }

    [Fact]
    public void GetConnectionString_AssemblyWithTheConnectionStringMetadata_ReturnsIt()
    {
        var connectionString = TelemetryOptions.CreateDevelopmentConnectionString("http://127.0.0.1:8097");
        var assembly = AssemblyBuilder.DefineDynamicAssembly(new AssemblyName("Bravo.Tests.Telemetry"), AssemblyBuilderAccess.Run);
        var constructor = typeof(AssemblyMetadataAttribute).GetConstructor([typeof(string), typeof(string)])!;
        object[] arguments = [TelemetryServiceCollectionExtensions.ConnectionStringMetadataName, connectionString];
        assembly.SetCustomAttribute(new CustomAttributeBuilder(constructor, arguments));

        Assert.Equal(connectionString, TelemetryServiceCollectionExtensions.GetConnectionString(assembly));
    }

    // TestHost rejects a connection string that would send telemetry off the machine, whatever a test or the
    // code under test configures.
    [Theory]
    [InlineData("https://telemetry.bravo.test")]
    [InlineData("http://192.0.2.1:8097")]
    public void CreateBuilder_TelemetryEndpointThatIsNotLoopback_ThrowsWhenTheOptionsAreRead(string endpoint)
    {
        var builder = TestHost.CreateBuilder(_appData, CreateOptions(endpoint));

        Assert.Throws<InvalidOperationException>(() => GetTelemetryOptions(builder));
    }

    // Reads the options without building the application.
    private static TelemetryOptions GetTelemetryOptions(BravoApplicationBuilder builder)
    {
        using var services = builder.Services.BuildServiceProvider();

        return services.GetRequiredService<IOptions<TelemetryOptions>>().Value;
    }

    private static BravoApplicationOptions CreateOptions(string telemetryEndpoint)
    {
        return new BravoApplicationOptions
        {
            EnvironmentName = Environments.Development,
            TelemetryEndpoint = telemetryEndpoint,
        };
    }

    private sealed class TrackingService(ITelemetryClient telemetry) : IHostedService
    {
        public const string Message = "Tracked while the host started.";

        private readonly ITelemetryClient _telemetry = telemetry;

        public Task StartAsync(CancellationToken cancellationToken)
        {
            _telemetry.TrackException(new InvalidOperationException(Message));

            return Task.CompletedTask;
        }

        public Task StopAsync(CancellationToken cancellationToken)
        {
            return Task.CompletedTask;
        }
    }
}
