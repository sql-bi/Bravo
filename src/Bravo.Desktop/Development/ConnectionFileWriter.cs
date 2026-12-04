using System;
using System.IO;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;
using Bravo.Api.Security;
using Bravo.Api.Server;
using Bravo.Desktop.Hosting;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;

namespace Bravo.Desktop.Development;

/// <summary>
/// Writes the API address and token to the file specified by <c>--dev-connection-file</c> after the host
/// starts, and deletes the file after the host stops. The file contains a JSON object such as
/// <c>{"address":"http://127.0.0.1:50000","token":"..."}</c>.
/// </summary>
/// <remarks>
/// The development server reads this file to give the web UI in a browser the same connection that the main
/// window provides in WebView2. Any process that can read the file can call the API.
/// </remarks>
internal sealed partial class ConnectionFileWriter(
    BravoApplicationOptions options,
    IApiAddressProvider apiAddress,
    ApiToken apiToken,
    ILogger<ConnectionFileWriter> logger) : IHostedLifecycleService
{
    private readonly string? _path = options.ConnectionFilePath;
    private readonly IApiAddressProvider _apiAddress = apiAddress;
    private readonly ApiToken _apiToken = apiToken;
    private readonly ILogger<ConnectionFileWriter> _logger = logger;
    private string? _writtenText;

    public Task StartingAsync(CancellationToken cancellationToken)
    {
        return Task.CompletedTask;
    }

    public Task StartAsync(CancellationToken cancellationToken)
    {
        return Task.CompletedTask;
    }

    // Write the file in StartedAsync rather than StartAsync. The port isn't assigned until the server, which is
    // also a hosted service, has started.
    public async Task StartedAsync(CancellationToken cancellationToken)
    {
        if (_path is null)
        {
            return;
        }

        var connection = new
        {
            address = _apiAddress.GetAddress().GetLeftPart(UriPartial.Authority),
            token = _apiToken.Value,
        };
        var text = JsonSerializer.Serialize(connection);

        // Write to a temporary file and then move it so that a reader never sees a partially written file. The
        // temporary file name is unique because another instance might be writing to the same path.
        var temporaryPath = $"{_path}.{Guid.NewGuid():N}.tmp";
        try
        {
            var directory = Path.GetDirectoryName(_path);
            if (!string.IsNullOrEmpty(directory))
            {
                Directory.CreateDirectory(directory);
            }

            await File.WriteAllTextAsync(temporaryPath, text, cancellationToken).ConfigureAwait(false);
            File.Move(temporaryPath, _path, overwrite: true);
            _writtenText = text;
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
        {
            // Like any other invalid argument, a path that can't be written doesn't prevent the application from
            // starting.
            Log.WriteFailed(_logger, exception, _path);
            TryDelete(temporaryPath);
        }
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
        if (_path is not null && _writtenText is not null)
        {
            try
            {
                // The token is valid only for the lifetime of this process, so don't leave the file behind. If
                // the text has changed, another instance that was started with the same path has replaced the
                // file, and the file is now that instance's to delete.
                if (File.ReadAllText(_path) == _writtenText)
                {
                    File.Delete(_path);
                }
            }
            catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
            {
                // Ignore the failure. A leftover file refers to a host that is no longer running.
            }
        }

        return Task.CompletedTask;
    }

    private static void TryDelete(string path)
    {
        try
        {
            File.Delete(path);
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
        {
            // Ignore the failure. The temporary file contains nothing that a reader looks for.
        }
    }

    private static partial class Log
    {
        [LoggerMessage(EventId = 1, Level = LogLevel.Warning, Message = "Failed to write the connection file {Path}.")]
        public static partial void WriteFailed(ILogger logger, Exception exception, string path);
    }
}
