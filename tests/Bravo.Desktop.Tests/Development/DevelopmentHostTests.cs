using System;
using System.IO;
using System.Linq;
using System.Net.Http;
using System.Text.Json;
using System.Threading.Tasks;
using Bravo.Api.Security;
using Bravo.Api.Server;
using Bravo.Api.Tests;
using Bravo.Desktop.Hosting;
using Bravo.Desktop.Tests.Hosting;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using Xunit;

namespace Bravo.Desktop.Tests.Development;

/// <summary>
/// Tests the host of a development build that was started for the web UI in a browser. It allows one
/// additional CORS origin and writes a connection file with its API address and token.
/// </summary>
public sealed class DevelopmentHostTests : IAsyncLifetime
{
    private const string DevelopmentOrigin = "http://127.0.0.1:8098";

    private readonly TemporaryDirectory _directory = new();
    private readonly BravoApplication _app;

    public DevelopmentHostTests()
    {
        var options = new BravoApplicationOptions
        {
            EnvironmentName = Environments.Development,
            AllowedOrigin = DevelopmentOrigin,
            ConnectionFilePath = ConnectionFilePath,
        };
        _app = TestHost.CreateBuilder(_directory, options).Build();
    }

    // The directory doesn't exist yet, so the host has to create it.
    private string ConnectionFilePath => _directory.Combine("dev", "host.json");

    public async ValueTask InitializeAsync()
    {
        await _app.StartAsync(TestContext.Current.CancellationToken);
    }

    public async ValueTask DisposeAsync()
    {
        await _app.DisposeAsync();
        _directory.Dispose();
    }

    [Fact]
    public async Task Start_ConnectionFile_HasTheAddressAndTheTokenOfTheApi()
    {
        var text = await File.ReadAllTextAsync(ConnectionFilePath, TestContext.Current.CancellationToken);

        using var connection = JsonDocument.Parse(text);
        var address = _app.Services.GetRequiredService<IApiAddressProvider>().GetAddress();
        var token = _app.Services.GetRequiredService<ApiToken>().Value;
        Assert.Equal(address.GetLeftPart(UriPartial.Authority), connection.RootElement.GetProperty("address").GetString());
        Assert.Equal(token, connection.RootElement.GetProperty("token").GetString());
    }

    [Fact]
    public async Task Stop_ConnectionFile_IsDeleted()
    {
        await _app.StopAsync(TestContext.Current.CancellationToken);

        Assert.False(File.Exists(ConnectionFilePath));
    }

    [Fact]
    public async Task Stop_ConnectionFileReplacedByAnotherInstance_IsNotDeleted()
    {
        const string OtherInstanceText = """{"address":"http://127.0.0.1:50000","token":"another"}""";
        await File.WriteAllTextAsync(ConnectionFilePath, OtherInstanceText, TestContext.Current.CancellationToken);

        await _app.StopAsync(TestContext.Current.CancellationToken);

        Assert.Equal(OtherInstanceText, await File.ReadAllTextAsync(ConnectionFilePath, TestContext.Current.CancellationToken));
    }

    [Fact]
    public async Task Start_ConnectionFileThatCannotBeWritten_StartsAndLogsAWarning()
    {
        // A directory already has the name of the file.
        var path = Directory.CreateDirectory(_directory.Combine("taken")).FullName;
        var options = new BravoApplicationOptions { EnvironmentName = Environments.Development, ConnectionFilePath = path };
        var logs = new RecordingLoggerProvider();
        var builder = TestHost.CreateBuilder(_directory, options);
        builder.Logging.AddProvider(logs);
        await using var app = builder.Build();

        await app.StartAsync(TestContext.Current.CancellationToken);

        var warning = Assert.Single(logs.Records, record => record.Level == LogLevel.Warning);
        Assert.Equal($"Failed to write the connection file {path}.", warning.Message);
        Assert.Empty(Directory.GetFiles(_directory.Path, "*.tmp"));
    }

    [Fact]
    public async Task Preflight_FromTheDevelopmentOrigin_IsAllowed()
    {
        using var response = await SendPreflightAsync(DevelopmentOrigin);

        Assert.Equal(DevelopmentOrigin, response.Headers.GetValues("Access-Control-Allow-Origin").Single());
    }

    [Fact]
    public async Task Preflight_FromAnotherOrigin_IsNotAllowed()
    {
        using var response = await SendPreflightAsync("http://127.0.0.1:8099");

        Assert.False(response.Headers.Contains("Access-Control-Allow-Origin"));
    }

    private async Task<HttpResponseMessage> SendPreflightAsync(string origin)
    {
        using var handler = new SocketsHttpHandler { UseProxy = false };
        using var client = new HttpClient(handler);
        var address = _app.Services.GetRequiredService<IApiAddressProvider>().GetAddress();
        using var request = new HttpRequestMessage(HttpMethod.Options, new Uri(address, "/application"));
        request.Headers.Add("Origin", origin);
        request.Headers.Add("Access-Control-Request-Method", "GET");
        request.Headers.Add("Access-Control-Request-Headers", "authorization");

        return await client.SendAsync(request, TestContext.Current.CancellationToken);
    }
}
