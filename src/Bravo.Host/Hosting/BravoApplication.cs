using System.Text.Json;
using Bravo.Host.Authentication;
using Bravo.Host.Bootstrap;
using Bravo.Host.ErrorHandling;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Routing;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace Bravo.Host.Hosting;

internal sealed partial class BravoApplication : IHost, IAsyncDisposable
{
    private readonly WebApplication _app;

    internal BravoApplication(WebApplication app)
    {
        _app = app;

        ConfigurePipeline();
        MapEndpoints();
    }

    public IServiceProvider Services => _app.Services;

    public static BravoApplicationBuilder CreateBuilder(string[] args)
    {
        return new BravoApplicationBuilder(args);
    }

    public HostConnectionInfo ConnectionInfo
    {
        get
        {
            var options = Services.GetRequiredService<IOptionsMonitor<ApiTokenAuthenticationOptions>>();
            var token = options.Get(ApiTokenAuthenticationDefaults.AuthenticationScheme).Token;

            return new HostConnectionInfo(_app.Urls.Single(), token);
        }
    }

    /// <summary>
    /// Lets the tests add their own routes before the application starts.
    /// </summary>
    internal IEndpointRouteBuilder Endpoints => _app;

    public Task StartAsync(CancellationToken cancellationToken = default)
    {
        return _app.StartAsync(cancellationToken);
    }

    public Task StopAsync(CancellationToken cancellationToken = default)
    {
        return _app.StopAsync(cancellationToken);
    }

    public async Task RunAsync(CancellationToken cancellationToken = default)
    {
        await StartAsync(cancellationToken);

        WriteConnectionInfo(Console.Out);
        await _app.WaitForShutdownAsync(cancellationToken);
    }

    public void Dispose() => ((IDisposable)_app).Dispose();

    public ValueTask DisposeAsync() => _app.DisposeAsync();

    internal void WriteConnectionInfo(TextWriter output)
    {
        var connection = ConnectionInfo;

        output.WriteLine(JsonSerializer.Serialize(connection, JsonSerializerOptions.Web));
        output.Flush();

        // A parent process already has the token from the line above, and it may keep the host's log.
        if (_app.Environment.IsDevelopment() && !ParentProcessWatcher.IsEnabled(_app.Configuration))
        {
            Log.WebUiAddress(_app.Logger, connection.Address, connection.Token);
        }
    }

    private void ConfigurePipeline()
    {
        _app.UseHostFiltering();
        _app.UseErrorHandling();
        _app.UseDefaultFiles();
        _app.UseStaticFiles();
        _app.UseAuthentication();
        _app.UseAuthorization();
    }

    private void MapEndpoints()
    {
        var api = _app.MapGroup("/api").RequireAuthorization();

        api.MapBootstrap();
    }

    private static partial class Log
    {
        [LoggerMessage(Level = LogLevel.Information, Message = "Open the web UI at {Address}/#token={Token}")]
        public static partial void WebUiAddress(ILogger logger, string address, string token);
    }
}
