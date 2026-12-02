using System;
using System.IO;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;
using Bravo.Api.Security;
using Bravo.Api.Server;
using Microsoft.Extensions.Hosting;

namespace Bravo.Desktop.Development;

/// <summary>
/// Writes the API address and token to the file that <c>--dev-connection-file</c> names, as the JSON object
/// <c>{"address":"http://127.0.0.1:50000","token":"..."}</c>, once the host has started, and deletes the file
/// when the host has stopped.
/// </summary>
/// <remarks>
/// The development server, <c>web/dev-server.mjs</c>, reads the file to define <c>window.bravoHost</c> for the web
/// UI in a browser, as <c>PageConnectionScript</c> does in WebView2.
/// </remarks>
internal sealed class ConnectionFileWriter(
    DevelopmentOptions options,
    IApiAddressProvider apiAddress,
    ApiToken apiToken) : IHostedLifecycleService
{
    private readonly DevelopmentOptions _options = options;
    private readonly IApiAddressProvider _apiAddress = apiAddress;
    private readonly ApiToken _apiToken = apiToken;

    public Task StartingAsync(CancellationToken cancellationToken)
    {
        return Task.CompletedTask;
    }

    public Task StartAsync(CancellationToken cancellationToken)
    {
        return Task.CompletedTask;
    }

    // StartedAsync, not StartAsync: it runs after every hosted service has started, the API server included, so
    // the port of the API is known.
    public async Task StartedAsync(CancellationToken cancellationToken)
    {
        if (_options.ConnectionFilePath is not { } path)
        {
            return;
        }

        var connection = new
        {
            address = _apiAddress.GetAddress().GetLeftPart(UriPartial.Authority),
            token = _apiToken.Value,
        };

        var folder = Path.GetDirectoryName(path);
        if (!string.IsNullOrEmpty(folder))
        {
            Directory.CreateDirectory(folder);
        }

        // Write a temporary file and move it: a reader never finds a partially written file.
        var temporaryPath = path + ".tmp";
        await File.WriteAllTextAsync(temporaryPath, JsonSerializer.Serialize(connection), cancellationToken)
            .ConfigureAwait(false);
        File.Move(temporaryPath, path, overwrite: true);
    }

    public Task StoppingAsync(CancellationToken cancellationToken)
    {
        return Task.CompletedTask;
    }

    public Task StopAsync(CancellationToken cancellationToken)
    {
        return Task.CompletedTask;
    }

    public Task StoppedAsync(CancellationToken cancellationToken)
    {
        if (_options.ConnectionFilePath is { } path)
        {
            try
            {
                // The token is valid only while this process runs: a file left behind would point the development
                // server to a host that has exited.
                File.Delete(path);
            }
            catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
            {
                // Best effort: web/dev-host.mjs deletes a file left behind before it starts the host again.
            }
        }

        return Task.CompletedTask;
    }
}
